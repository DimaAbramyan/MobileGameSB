using System;

[Serializable]
public sealed class AbsoluteContourRunBuff : RankedCombatRunBuff
{
    public const string Key = "absolute-contour";
    public AbsoluteContourRunBuff() : base(Key, "Absolute Contour", 1) { }
    public override ContentRarity Rarity => ContentRarity.Legendary;
    internal override int HardLevelLimit => 1;
    public override string DisplayName => RunBuffLocale.Translate(base.DisplayName, "Абсолютный контур",
        "Absoluter Kreislauf", "Circuito absoluto", "Circuit absolu", "絶対回路", "Circuito absoluto", "绝对回路");
    protected override string DescribeRank(int rank) => RunBuffLocale.Translate(
        "When damage breaks a unit of barrier, the affected ship fully restores its shield after the hit.",
        "Когда урон разрушает единицу барьера, щит этого корабля полностью восстанавливается после попадания.",
        "Verliert ein Schiff durch Schaden einen Barrierepunkt, wird sein Schild nach dem Treffer vollständig wiederhergestellt.",
        "Cuando el daño rompe un punto de barrera, la nave afectada recupera todo su escudo tras el impacto.",
        "Quand des dégâts brisent un point de barrière, le vaisseau touché récupère tout son bouclier après l’impact.",
        "ダメージでバリアを1失うと、被弾処理後にその機体のシールドが全回復する。",
        "Quando o dano destrói um ponto de barreira, a nave atingida recupera todo o escudo após o impacto.",
        "受到伤害并损失1点屏障时，该战机在本次受击结算后完全恢复护盾。");
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.RestoreShieldOnBarrierBreak = true;
}

[Serializable]
public sealed class AnnihilationRunBuff : RankedCombatRunBuff
{
    public const string Key = "annihilation";
    public AnnihilationRunBuff() : base(Key, "Annihilation", 1) { }
    public override ContentRarity Rarity => ContentRarity.Legendary;
    internal override int HardLevelLimit => 1;
    public override string DisplayName => RunBuffLocale.Translate(base.DisplayName, "Аннигиляция",
        "Vernichtung", "Aniquilación", "Annihilation", "消滅", "Aniquilação", "湮灭");
    protected override string DescribeRank(int rank) => RunBuffLocale.Translate(
        "Abilities that destroy enemy projectiles can destroy one tougher projectile category.",
        "Способности, уничтожающие вражеские снаряды, могут уничтожать снаряды на одну категорию прочности выше.",
        "Fähigkeiten, die feindliche Projektile zerstören, können auch die nächsthöhere Widerstandsklasse zerstören.",
        "Las habilidades que destruyen proyectiles enemigos también pueden destruir los de la siguiente categoría de resistencia.",
        "Les capacités qui détruisent les projectiles ennemis peuvent aussi détruire ceux de la catégorie de résistance supérieure.",
        "敵弾を破壊できるアビリティは、耐久カテゴリが1段階上の敵弾も破壊できる。",
        "Habilidades que destroem projéteis inimigos também destroem os da categoria de resistência seguinte.",
        "可摧毁敌方弹体的技能，其可摧毁的弹体耐久类别提高一级。");
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.UpgradeAbilityProjectileDestruction = true;
}

[Serializable]
public sealed class EnergyOverloadRunBuff : RankedCombatRunBuff
{
    public const string Key = "energy-overload";
    public const int BarrierUnitsForMaximum = 5;
    public EnergyOverloadRunBuff() : base(Key, "Energy Overload") { }
    public override ContentRarity Rarity => ContentRarity.Epic;
    public override string DisplayName => RunBuffLocale.Translate(base.DisplayName, "Энергетическая перегрузка",
        "Energieüberlastung", "Sobrecarga de energía", "Surcharge énergétique", "エネルギー過負荷", "Sobrecarga de energia", "能量过载");
    private static int PercentPerBarrier(int rank) => rank >= 2 ? 10 : 5;
    protected override string DescribeRank(int rank)
    {
        int bonus = PercentPerBarrier(rank);
        int cap = bonus * BarrierUnitsForMaximum;
        return RunBuffLocale.Translate(
            $"A ship deals +{bonus}% damage per current temporary or permanent barrier point, up to +{cap}%.",
            $"Урон корабля увеличивается на {bonus}% за каждую текущую единицу временного или постоянного барьера, максимум на {cap}%.",
            $"Pro aktuellem temporären oder permanenten Barrierepunkt verursacht ein Schiff +{bonus}% Schaden, bis zu +{cap}%.",
            $"La nave inflige +{bonus}% de daño por cada punto actual de barrera temporal o permanente, hasta +{cap}%.",
            $"Le vaisseau inflige +{bonus}% de dégâts par point actuel de barrière temporaire ou permanente, jusqu’à +{cap}%.",
            $"現在の一時・永続バリア1につき、その機体の与ダメージが+{bonus}%。最大+{cap}%。",
            $"A nave causa +{bonus}% de dano por ponto atual de barreira temporária ou permanente, até +{cap}%.",
            $"该战机每拥有1点临时或永久屏障，伤害提高{bonus}%，最多提高{cap}%。");
    }
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.BarrierDamagePerUnit = PercentPerBarrier(progress.level) * .01f;
}

[Serializable]
public sealed class CrystallizationRunBuff : RankedCombatRunBuff
{
    public const string Key = "crystallization";
    public CrystallizationRunBuff() : base(Key, "Crystallization", 3) { }
    public override ContentRarity Rarity => ContentRarity.Epic;
    internal override int HardLevelLimit => 3;
    public override string DisplayName => RunBuffLocale.Translate(base.DisplayName, "Кристаллизация",
        "Kristallisation", "Cristalización", "Cristallisation", "結晶化", "Cristalização", "结晶化");
    protected override string DescribeRank(int rank) => RunBuffLocale.Translate(
        $"Each ship converts the first {rank} points of temporary barrier it gains per battle into permanent barrier.",
        $"Первые {rank} ед. временного барьера, полученные каждым кораблём за бой, становятся постоянными.",
        $"Jedes Schiff wandelt pro Kampf die ersten {rank} erhaltenen temporären Barrierepunkte in permanente um.",
        $"Cada nave convierte en permanentes sus primeros {rank} puntos de barrera temporal obtenidos en cada combate.",
        $"Chaque vaisseau convertit en barrière permanente ses {rank} premiers points de barrière temporaire obtenus par combat.",
        $"各機体が戦闘ごとに最初に獲得する一時バリア{rank}を永続バリアに変換する。",
        $"Cada nave converte em permanentes seus primeiros {rank} pontos de barreira temporária recebidos por batalha.",
        $"每架战机在每场战斗中最先获得的{rank}点临时屏障转化为永久屏障。");
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.CrystallizationLimit = progress.level;
}
