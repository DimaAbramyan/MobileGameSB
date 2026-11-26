using System;
using System.Reflection;
using NUnit.Framework;
public sealed class InfinitePreparationTests
{
 static void Run(string name) {try{Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor",true).GetMethod(name).Invoke(null,null);}catch(TargetInvocationException e){throw e.InnerException;}}
 [Test] public void InspectorProfilesAndSelectedGeneratorContext()=>Run("PreparationProfiles");
 [Test] public void PaymentRefundAndDuplicateProtection()=>Run("EntryDebitRefundAndDuplicate");
 [Test] public void CrashBeforeCheckpointRestoresPayment()=>Run("InterruptedEntryRefundsOnReload");
 [Test] public void CommittedCheckpointAndResumeDoNotChargeAgain()=>Run("FirstCheckpointCommitsAndResumeIsFree");
 [Test] public void InsufficientFundsAndWriteFailureDoNotLoseMetal()=>Run("EntryInsufficientAndWriteFailure");
 [Test] public void BoundsRespectSafeAreaAndExistingBars()=>Run("PreparationBoundsStayInsideBarsAndSafeArea");
}
