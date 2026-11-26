using UnityEngine;

public sealed partial class DirectedEnemySubWave
{
    public bool TryValidateCompositionTranslation(out string error)
    {
        error = null;
        if (formationCoordinateSpace == DirectedWaveCoordinateSpace.World)
            error = "Formation uses absolute World coordinates.";
        else if (!IsCompositionLocal(formationPointsRoot) || !IsCompositionLocal(spawnPoint))
            error = "Formation/spawn Transform is outside the source subtree.";
        else if (!IsCompositionLocal(FormationBehaviour != null ? FormationBehaviour.transform : null)
                 || !IsCompositionLocal(PhaseEntryBehaviour != null ? PhaseEntryBehaviour.transform : null)
                 || !IsCompositionLocal(PostBehaviourComponent != null ? PostBehaviourComponent.transform : null)
                 || !IsCompositionLocal(AttackPatternBehaviour != null ? AttackPatternBehaviour.transform : null))
            error = "A behaviour component is outside the source subtree.";
        else if (HasPhaseEntry && pathCoordinateSpace == DirectedWaveCoordinateSpace.World)
            error = "Phase Entry uses absolute World coordinates.";
        else if ((formationCoordinateSpace == DirectedWaveCoordinateSpace.LocalToSpawnPoint
                  || HasPhaseEntry && pathCoordinateSpace == DirectedWaveCoordinateSpace.LocalToSpawnPoint) && spawnPoint == null)
            error = "LocalToSpawnPoint requires a spawn point inside the source subtree.";
        else if (HasPostBehaviour) error = ValidateCompositionCommands(postCommands, 0);
        return error == null;
    }
    private bool IsCompositionLocal(Transform value) => value == null || value == transform || value.IsChildOf(transform);
    private string ValidateCompositionCommands(DirectedWavePostCommand[] commands, int depth)
    {
        if (commands == null) return null;
        if (depth > 32) return "Post command nesting exceeds the composition validation limit.";
        foreach (var command in commands)
        {
            if (command == null || !command.enabled) continue;
            if (command.type == DirectedWavePostCommandType.Patrol && patrolPoints != null && patrolPoints.Length > 0
                && (patrolCoordinateSpace == DirectedWaveCoordinateSpace.World
                    || patrolCoordinateSpace == DirectedWaveCoordinateSpace.LocalToSpawnPoint && spawnPoint == null))
                return "Patrol uses an absolute/unresolved route.";
            if (command.type == DirectedWavePostCommandType.LocalMovement
                && (command.targetOffsetCoordinateSpace == DirectedWaveCoordinateSpace.World
                    || command.targetOffsetCoordinateSpace == DirectedWaveCoordinateSpace.LocalToSpawnPoint && spawnPoint == null))
                return "Local Movement targets an absolute/unresolved center.";
            if (command.type == DirectedWavePostCommandType.FormationReorder && command.formationReorderUseTargetCenter)
                return "Formation Reorder targets an absolute World center.";
            string error = ValidateCompositionCommands(command.parallelCommands, depth + 1)
                ?? ValidateCompositionCommands(command.loopCommands, depth + 1);
            if (error != null) return error;
        }
        return null;
    }

    // Called only by an owning composition. Normal Classic subwave lifetime is unchanged.
    public void StopCompositionInstance()
    {
        if (enemyManager != null) enemyManager.OnEnemyDestroyed -= HandleEnemyDestroyed;
        StopAllCoroutines();
        if (AttackPatternBehaviour != null) AttackPatternBehaviour.enabled = false;
        foreach (var enemy in aliveEnemies)
        {
            if (enemy == null) continue;
            enemy.gameObject.SetActive(false);
            enemyManager?.enemyList?.Remove(enemy); // No Dying(), rewards or kill count.
            Destroy(enemy.gameObject);
        }
        aliveEnemies.Clear();
        gameObject.SetActive(false);
    }
}
