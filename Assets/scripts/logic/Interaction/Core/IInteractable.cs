namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>统一世界交互契约：仅包含交互前校验与交互执行。</summary>
    public interface IInteractable
    {
        bool CanInteract(in InteractionContext context, out string reason);
        bool TryInteract(in InteractionContext context);
    }
}
