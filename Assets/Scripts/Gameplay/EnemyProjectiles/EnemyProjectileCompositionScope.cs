using Unity.Collections;
using Unity.Entities;

// Optional ownership, used only by composed Waves. Ordinary projectiles keep their existing path.
public struct EnemyProjectileCompositionOwner : IComponentData
{
    public int Id;
}

public sealed partial class EnemyProjectileEcsSpawner
{
    private int compositionOwner;
    public EnemyProjectileEcsSpawner CreateCompositionScope(int ownerId)
    {
        if (ownerId == 0) throw new System.ArgumentException("A nonzero composition owner is required.");
        var scope = new EnemyProjectileEcsSpawner { collisionRegistry = collisionRegistry, compositionOwner = ownerId };
        collisionRegistry.RegisterCompositionSpawner(ownerId, scope);
        return scope;
    }
    private void TagCompositionTemplate(Entity template)
    {
        if (compositionOwner != 0)
            entityManager.AddComponentData(template, new EnemyProjectileCompositionOwner { Id = compositionOwner });
    }
    private bool DestroyCompositionEntities()
    {
        if (compositionOwner == 0) return false;
        entityManager.CompleteAllTrackedJobs();
        using var query = entityManager.CreateEntityQuery(new EntityQueryDesc {
            All = new[] { ComponentType.ReadOnly<EnemyProjectileCompositionOwner>() },
            Options = EntityQueryOptions.IncludePrefab | EntityQueryOptions.IncludeDisabledEntities });
        using var entities = query.ToEntityArray(Allocator.Temp);
        for (int i = 0; i < entities.Length; i++)
            if (entityManager.GetComponentData<EnemyProjectileCompositionOwner>(entities[i]).Id == compositionOwner)
                entityManager.DestroyEntity(entities[i]);
        return true;
    }
}
