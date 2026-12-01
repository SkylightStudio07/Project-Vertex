[System.Serializable]
public sealed class ClearBlockEffect : CardEffect
{
    public EffectTargetSelector targets = new(EffectTargetMode.AllOpponents);

    public override void Execute(CardContext context)
    {
        if (context?.State == null) return;
        foreach (var target in targets.Resolve(context))
            target.ResetBlock();
    }
}
