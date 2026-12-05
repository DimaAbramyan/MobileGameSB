using System;
using UnityEngine;

[Serializable]
public abstract class RankedCombatRunBuff : RunBuffDefinition
{
    protected RankedCombatRunBuff(string id, string name, int ranks = 2) : base(id, name, "", ranks) { }
    public override ContentRarity Rarity => ContentRarity.Rare;
    internal override int HardLevelLimit => 2;
    public override bool SupportsMode(BattleMode mode) => mode is BattleMode.Infinite or BattleMode.Mutation;
    public override string Description => DescribeRank(1);
    public override string OfferDescription(int currentLevel) => DescribeRank(currentLevel + 1);
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels) => DescribeRank(progress.level);
    protected abstract string DescribeRank(int rank);
    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    { reason = null; return true; }
}

[Serializable]
public sealed class EmergencyShieldRunBuff : RankedCombatRunBuff
{
    public const string Key = "emergency-shield";
    public EmergencyShieldRunBuff() : base(Key, "Emergency Shield") { }
    public override string DisplayName => RunBuffLocale.Translate(base.DisplayName, "Аварийка",
        "Notschild", "Escudo de emergencia", "Bouclier d’urgence", "緊急シールド", "Escudo de emergência", "应急屏障");
    protected override string DescribeRank(int rank) => RunBuffLocale.Translate(
        $"When its shield is depleted, a ship gains {rank} temporary barrier. Once per battle per ship.",
        $"При полном истощении щита корабль получает {rank} ед. временного барьера. Один раз за бой для каждого корабля.",
        $"Wird der Schild aufgebraucht, erhält das Schiff {rank} temporäre Barrierepunkte. Einmal pro Kampf und Schiff.",
        $"Al agotarse su escudo, la nave obtiene {rank} puntos de barrera temporal. Una vez por nave y combate.",
        $"Quand son bouclier est épuisé, le vaisseau gagne {rank} points de barrière temporaire. Une fois par combat et par vaisseau.",
        $"シールドが尽きると、一時バリアを{rank}獲得する。各機体につき1戦闘に1回。",
        $"Quando o escudo se esgota, a nave ganha {rank} pontos de barreira temporária. Uma vez por nave a cada batalha.",
        $"护盾耗尽时，战机获得{rank}点临时屏障。每架战机每场战斗限触发一次。");
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.EmergencyBarrier = progress.level;
}

[Serializable]
public sealed class DangerCloseRunBuff : RankedCombatRunBuff
{
    public const string Key = "danger-close";
    public DangerCloseRunBuff() : base(Key, "Danger Close") { }
    internal const int FirstThreshold = 300;
    public override string DisplayName => RunBuffLocale.Translate(base.DisplayName, "Опасная близость",
        "Gefährliche Nähe", "Proximidad peligrosa", "Proximité dangereuse", "危険な接近", "Proximidade perigosa", "危险距离");
    private static int Threshold(int rank) => rank >= 2 ? 250 : FirstThreshold;
    protected override string DescribeRank(int rank)
    {
        int threshold = Threshold(rank);
        return RunBuffLocale.Translate(
            $"A ship gains 1 temporary barrier per {threshold} Grazing charges earned. Each ship's progress carries over between battles.",
            $"Корабль получает 1 ед. временного барьера за каждые {threshold} полученных зарядов Grazing. Прогресс у каждого корабля свой и сохраняется между боями.",
            $"Ein Schiff erhält 1 temporären Barrierepunkt je {threshold} gesammelte Grazing-Ladungen. Der Fortschritt bleibt pro Schiff zwischen Kämpfen erhalten.",
            $"La nave obtiene 1 punto de barrera temporal por cada {threshold} cargas de Grazing conseguidas. El progreso de cada nave se conserva entre combates.",
            $"Le vaisseau gagne 1 point de barrière temporaire par tranche de {threshold} charges de Grazing obtenues. La progression de chaque vaisseau est conservée entre les combats.",
            $"グレイズチャージを{threshold}獲得するごとに一時バリアを1獲得する。進行度は機体ごとに戦闘間で引き継がれる。",
            $"A nave ganha 1 ponto de barreira temporária a cada {threshold} cargas de Grazing obtidas. O progresso de cada nave é mantido entre batalhas.",
            $"战机每获得{threshold}层擦弹充能，就获得1点临时屏障。各战机独立累计，进度在战斗间保留。");
    }
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.GrazingBarrierThreshold = Threshold(progress.level);
}

[Serializable]
public sealed class RetaliationRunBuff : RankedCombatRunBuff
{
    public const string Key = "retaliation";
    public const float Duration = 5f;
    public RetaliationRunBuff() : base(Key, "Retaliation") { }
    public override string DisplayName => RunBuffLocale.Translate(base.DisplayName, "Ответная реакция",
        "Vergeltung", "Represalia", "Riposte", "反撃", "Retaliação", "反击");
    private static float Bonus(int rank) => rank >= 2 ? .40f : .25f;
    protected override string DescribeRank(int rank)
    {
        string bonus = AdditiveRunBuff.Bonus(Bonus(rank));
        return RunBuffLocale.Translate(
            $"Losing a unit of temporary or permanent barrier grants that ship {bonus} fire rate for {Duration:0}s. Retriggering refreshes the duration.",
            $"Разрушение единицы временного или постоянного барьера даёт кораблю {bonus} к скорострельности на {Duration:0} сек. Повторное срабатывание обновляет время.",
            $"Verliert ein Schiff einen temporären oder permanenten Barrierepunkt, steigt seine Feuerrate {Duration:0} Sek. lang um {bonus}. Erneutes Auslösen erneuert die Dauer.",
            $"Perder un punto de barrera temporal o permanente da a la nave {bonus} de cadencia durante {Duration:0} s. Volver a activarlo renueva la duración.",
            $"Perdre un point de barrière temporaire ou permanente donne au vaisseau {bonus} de cadence de tir pendant {Duration:0} s. Un nouveau déclenchement renouvelle la durée.",
            $"一時または永続バリアを1失うと、その機体の連射速度が{Duration:0}秒間{bonus}。再発動で効果時間を更新する。",
            $"Perder um ponto de barreira temporária ou permanente concede à nave {bonus} de cadência de tiro por {Duration:0} s. Uma nova ativação renova a duração.",
            $"损失1点临时或永久屏障时，该战机射速{bonus}，持续{Duration:0}秒。再次触发会刷新持续时间。");
    }
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.RetaliationFireRateBonus = Bonus(progress.level);
}

[Serializable]
public sealed class TransmutationRunBuff : RankedCombatRunBuff
{
    public const string Key = "transmutation";
    public TransmutationRunBuff() : base(Key, "Transmutation") { }
    public override string DisplayName => RunBuffLocale.Translate(base.DisplayName, "Преобразование",
        "Umwandlung", "Transmutación", "Transmutation", "変換", "Transmutação", "转化");
    protected override string DescribeRank(int rank) => RunBuffLocale.Translate(
        $"An enemy projectile destroyed by the player, their weapons, or abilities drops {rank} metal.",
        $"Из уничтоженного игроком, его оружием или способностью вражеского снаряда выпадает {rank} ед. металла.",
        $"Ein durch den Spieler, seine Waffen oder Fähigkeiten zerstörtes feindliches Projektil lässt {rank} Metall fallen.",
        $"Un proyectil enemigo destruido por el jugador, sus armas o habilidades suelta {rank} de metal.",
        $"Un projectile ennemi détruit par le joueur, ses armes ou ses capacités laisse tomber {rank} unités de métal.",
        $"プレイヤーやその武器、アビリティが敵弾を破壊すると、メタルを{rank}落とす。",
        $"Um projétil inimigo destruído pelo jogador, suas armas ou habilidades deixa cair {rank} de metal.",
        $"玩家或其武器、技能摧毁敌方弹体时，会掉落{rank}单位金属。");
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.ProjectileMetal = progress.level;
}

[Serializable]
public sealed class ShieldDischargeRunBuff : RunBuffDefinition
{
    public const string Key = "shield-discharge";
    [SerializeField, Min(1f)] private float upgradedRadiusMultiplier = 1.3f;

    public ShieldDischargeRunBuff() : base(Key, "Shield Discharge", "", 2) { }
    public override ContentRarity Rarity => ContentRarity.Rare;
    internal override int HardLevelLimit => 2;
    public override bool IsConfigured => base.IsConfigured && RunBuffLocale.ValidMultiplier(upgradedRadiusMultiplier);
    public override string DisplayName => RunBuffLocale.IsRussian ? "Разряд щита" : base.DisplayName;
    public override string Description => DescribeLevel(1);
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels) => DescribeLevel(progress.level);
    public override string OfferDescription(int currentLevel) => DescribeLevel(currentLevel + 1);

    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = null;
        return true;
    }

    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
    {
        modifiers.ClearProjectilesOnShieldDamage = true;
        if (progress.level >= 2) modifiers.HitProjectileClearRadius *= upgradedRadiusMultiplier;
    }

    private string DescribeLevel(int level)
    {
        if (level < 2)
            return RunBuffLocale.IsRussian
                ? "I. Потеря щита запускает очистку ближайших снарядов, как при потере здоровья корпуса."
                : "I. Losing shield points clears nearby projectiles as hull damage does.";
        float increase = (upgradedRadiusMultiplier - 1f) * 100f;
        return RunBuffLocale.IsRussian
            ? $"II. Очистка срабатывает при потере щита или корпуса. Радиус увеличен на {increase:0.##}%."
            : $"II. Shield and hull damage clear nearby projectiles in a {increase:0.##}% larger radius.";
    }
}

[Serializable]
public sealed class GlassCannonRunBuff : RunBuffDefinition
{
    public const string Key = "glass-cannon";
    [SerializeField, Min(1f)] private float intactDamageMultiplier = 1.3f;
    [SerializeField, Range(.01f, 1f)] private float damagedDamageMultiplier = .9f;

    public GlassCannonRunBuff() : base(Key, "Glass Cannon", "") { }
    public override ContentRarity Rarity => ContentRarity.Epic;
    internal override int HardLevelLimit => 1;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Стеклянная пушка" : base.DisplayName;
    public override bool IsConfigured => base.IsConfigured && RunBuffLocale.ValidMultiplier(intactDamageMultiplier)
        && damagedDamageMultiplier >= .01f && damagedDamageMultiplier <= 1f;
    public override string Description
    {
        get
        {
            float bonus = (intactDamageMultiplier - 1f) * 100f;
            float penalty = (1f - damagedDamageMultiplier) * 100f;
            return RunBuffLocale.IsRussian
                ? $"В начале боя у каждого корабля +{bonus:0.##}% к урону оружия. Первая потеря здоровья корпуса заменяет бонус на −{penalty:0.##}% до конца боя."
                : $"Each ship starts battle with +{bonus:0.##}% weapon damage. Its first hull damage replaces this with −{penalty:0.##}% until battle ends.";
        }
    }

    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = null;
        return true;
    }

    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
    {
        modifiers.HasGlassCannon = true;
        modifiers.IntactWeaponDamage *= intactDamageMultiplier;
        modifiers.DamagedWeaponDamage *= damagedDamageMultiplier;
    }
}
