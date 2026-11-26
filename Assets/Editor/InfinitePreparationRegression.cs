using System;
using System.IO;
using UnityEditor;
using UnityEngine;
public static partial class InfiniteModeRegression
{
    public static void PreparationProfiles()
    {
        var c=AssetDatabase.LoadAssetAtPath<InfiniteModeConfig>("Assets/Config/Infinite/InfiniteMode.asset");
        Check(c.preparationProfiles.Length==3 && c.difficulty==c.preparationProfiles[1],"Hard must be default");
        int[] costs={100,250,500};float[] multipliers={1,1.5f,2};
        for(int i=0;i<3;i++)Check(c.preparationProfiles[i].entryMetalCost==costs[i]&&c.preparationProfiles[i].plannedRewardMultiplier==multipliers[i],"Profile values are not configured");
        using var f=new Fixture();var p=f.Asset<InfiniteDifficultyProfile>();p.id="chosen-profile";p.initialThreatBudget=17;p.threatGrowthPerLevel=3;
        f.config.preparationProfiles=new[]{p};Check(f.run.TryStartNew(53,p,out _),"Selected profile rejected");
        Check(f.run.Current.difficulty.profileId==p.id&&f.run.Current.level.threatBudget==17,"Selected context was not passed to generator");
    }
    public static void EntryDebitRefundAndDuplicate()
    {
        using var f=new Fixture();f.wallet.Add(ResourceKind.Metal,1000);f.saves.Flush();f.Start();f.config.difficulty.entryMetalCost=250;
        var entry=new InfiniteEntryService(f.saves,f.wallet);
        Check(entry.TryReserve(f.run.Current,f.config.difficulty,out _),"Payment failed");
        Check(f.wallet.Metal==750&&entry.HasPendingEntry,"Debit and receipt must be persisted together");
        Check(!entry.TryReserve(f.run.Current,f.config.difficulty,out _)&&f.wallet.Metal==750,"Double debit");
        Check(entry.RefundPending()&&entry.RefundPending()&&f.wallet.Metal==1000&&!entry.HasPendingEntry,"Refund must be idempotent");
        Check(new SaveManager(f.root).ReadProgression().resources.metal==1000,"Refund not persisted");
    }
    public static void InterruptedEntryRefundsOnReload()
    {
        using var f=new Fixture();f.wallet.Add(ResourceKind.Metal,1000);f.saves.Flush();f.Start();f.config.difficulty.entryMetalCost=250;
        Check(new InfiniteEntryService(f.saves,f.wallet).TryReserve(f.run.Current,f.config.difficulty,out _),"Payment failed");
        var restored=new SaveManager(f.root);var wallet=new PlayerResourceWallet(f.resources,restored);
        var service=new InfiniteEntryService(restored,wallet);
        Check(wallet.Metal==1000&&!service.HasPendingEntry,"Interrupted scene launch lost metal");
        new InfiniteEntryService(restored,wallet);Check(wallet.Metal==1000,"Recovery refunded twice");
    }
    public static void FirstCheckpointCommitsAndResumeIsFree()
    {
        using var f=new Fixture();f.wallet.Add(ResourceKind.Metal,1000);f.saves.Flush();f.Start();f.config.difficulty.entryMetalCost=250;
        var service=new InfiniteEntryService(f.saves,f.wallet);Check(service.TryReserve(f.run.Current,f.config.difficulty,out _),"Payment failed");
        Check(f.checkpoint.Capture(f.Snapshot())&&!service.HasPendingEntry,"First checkpoint must consume receipt atomically");
        Check(f.checkpoint.TryPrepareContinue()&&f.wallet.Metal==750,"Resume charged a second entry");
        new InfiniteEntryService(f.saves,f.wallet);Check(f.wallet.Metal==750,"Committed entry was refunded");
    }
    public static void EntryInsufficientAndWriteFailure()
    {
        using var f=new Fixture();f.Start();f.config.difficulty.entryMetalCost=250;var service=new InfiniteEntryService(f.saves,f.wallet);
        Check(!service.TryReserve(f.run.Current,f.config.difficulty,out var error)&&error=="infinite.error.metal"&&!service.HasPendingEntry,"Insufficient funds launched");
        f.wallet.Add(ResourceKind.Metal,1000);f.saves.Flush();
        using(var locked=new FileStream(f.saves.ProfilePath,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
            Check(!service.TryReserve(f.run.Current,f.config.difficulty,out _)&&f.wallet.Metal==1000&&!service.HasPendingEntry,"Failed write retained a debit");
        Check(f.saves.Flush()&&new SaveManager(f.root).ReadProgression().resources.metal==1000,"Rollback retry lost metal");
    }
    public static void PreparationBoundsStayInsideBarsAndSafeArea()
    {
        foreach(var size in new[]{new Vector2(720,1280),new Vector2(1080,2340),new Vector2(1536,2048),new Vector2(1080,1620)})
        {
            var center=new Rect(0,0,size.x,size.y);var safe=new Rect(20,30,size.x-40,size.y-70);
            var top=new Rect(0,size.y-180,size.x,100);var bottom=new Rect(0,0,size.x,160);
            Check(InfinitePreparationBounds.ValidSafeArea((int)size.x,(int)size.y,new Rect(0,0,size.x+10,size.y+10))==center,"Stale simulator safe area was accepted");
            var area=InfinitePreparationBounds.Available(center,safe,top,bottom);
            Check(area.xMin>=safe.xMin&&area.xMax<=safe.xMax&&area.yMin>=bottom.yMax&&area.yMax<=top.yMin,"Preparation overlaps persistent bars or unsafe area");
        }
    }
}
