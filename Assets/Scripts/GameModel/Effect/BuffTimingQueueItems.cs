using System;
using MortalGame.GameData;
using System.Collections.Generic;
using System.Linq;
using Optional;

namespace MortalGame.GameModel
{

    internal sealed record CharacterBuffReactionCandidate(
        ICharacterEntity Character,
        ICharacterBuffEntity Buff);

    internal sealed record CardBuffReactionCandidate(
        ICardEntity Card,
        ICardBuffEntity Buff);

    internal sealed record CardFormOverrideReactionCandidate(
        ICardEntity Card,
        CardFormOverrideState State);

    internal sealed record PlayerBuffReactionCandidate(
        IPlayerEntity Player,
        IPlayerBuffEntity Buff);

    internal sealed record TimingReactionSnapshot(
        UpdateTimingAction Action,
        IReadOnlyList<PlayerBuffReactionCandidate> PlayerBuffs,
        IReadOnlyList<CharacterBuffReactionCandidate> CharacterBuffs,
        IReadOnlyList<CardBuffReactionCandidate> CardBuffs,
        IReadOnlyList<CardFormOverrideReactionCandidate> CardFormOverrides,
        IReadOnlyList<ICardEntity> Cards);

    internal sealed record TimingDispatchPlan(
        IReadOnlyList<EffectQueueItem> GeneralReactionItems,
        IReadOnlyList<EffectQueueItem> FormTransitionItems)
    {
        public IReadOnlyList<EffectQueueItem> OrderedItems => GeneralReactionItems
            .Concat(FormTransitionItems)
            .ToArray();
    }

    internal sealed record TriggerTimingQueueItem(
        GameplayManager Manager,
        GameTiming Timing,
        IActionSource Source) : EffectQueueItem((TriggerContext)null)
    {
        public override EffectResult Execute(IEffectQueueContext queue)
        {
            // 本次候選先固定；即使觀察 Action 時到期移除，最後一次反應與已排隊效果仍照常執行。
            // 移除僅影響後續 Timing 的候選集合，不回頭取消既有工作。
            var snapshot = Manager.CreateTimingReactionSnapshot(Timing, Source);
            var events = new List<IGameEvent>(Manager.ObserveRootAction(snapshot.Action));
            var items = TimingDispatchPlanner.Create(Manager, snapshot).OrderedItems;
            for (var i = items.Count - 1; i >= 0; i--)
            {
                queue.Enqueue(items[i], EffectQueuePosition.Immediate);
            }

            return new EffectResult(Array.Empty<BaseResultAction>(), events);
        }
    }

    internal sealed record TriggeredPlayerBuffEffectQueueItem(
        GameplayManager Manager,
        TriggerContext Context,
        IPlayerBuffEffect Effect,
        IActionSource TriggerBuffSource) : EffectQueueItem(Context)
    {
        public override EffectResult Execute(IEffectQueueContext queue)
        {
            queue.Enqueue(new EffectQueueItem[]
            {
                new TriggerTimingQueueItem(Manager, GameTiming.BeforeTriggerBuffEffect, TriggerBuffSource),
                new PlayerBuffEffectExecutionQueueItem(Context, Effect),
                new TriggerTimingQueueItem(Manager, GameTiming.AfterTriggerBuffEffect, TriggerBuffSource)
            }, EffectQueuePosition.Immediate);
            return EffectResult.Empty;
        }
    }

    internal sealed record TriggeredCharacterBuffEffectQueueItem(
        GameplayManager Manager,
        TriggerContext Context,
        ICharacterBuffEffect Effect,
        IActionSource TriggerBuffSource) : EffectQueueItem(Context)
    {
        public override EffectResult Execute(IEffectQueueContext queue)
        {
            queue.Enqueue(new EffectQueueItem[]
            {
                new TriggerTimingQueueItem(Manager, GameTiming.BeforeTriggerBuffEffect, TriggerBuffSource),
                new CharacterBuffEffectExecutionQueueItem(Context, Effect),
                new TriggerTimingQueueItem(Manager, GameTiming.AfterTriggerBuffEffect, TriggerBuffSource)
            }, EffectQueuePosition.Immediate);
            return EffectResult.Empty;
        }
    }

    internal sealed record TriggeredCardBuffEffectQueueItem(
        GameplayManager Manager,
        TriggerContext Context,
        ICardBuffEffect Effect,
        IActionSource TriggerBuffSource) : EffectQueueItem(Context)
    {
        public override EffectResult Execute(IEffectQueueContext queue)
        {
            queue.Enqueue(new EffectQueueItem[]
            {
                new TriggerTimingQueueItem(Manager, GameTiming.BeforeTriggerBuffEffect, TriggerBuffSource),
                new CardBuffEffectExecutionQueueItem(Context, Effect),
                new TriggerTimingQueueItem(Manager, GameTiming.AfterTriggerBuffEffect, TriggerBuffSource)
            }, EffectQueuePosition.Immediate);
            return EffectResult.Empty;
        }
    }

    internal sealed record PlayerBuffEffectExecutionQueueItem(
        TriggerContext Context,
        IPlayerBuffEffect Effect) : EffectQueueItem(Context)
    {
        public override EffectResult Execute(IEffectQueueContext queue)
        {
            var commands = EffectDataResolver.ResolvePlayerBuffEffect(Context, Effect);
            queue.Enqueue(Context, commands, EffectQueuePosition.Immediate);
            return EffectResult.Empty;
        }
    }

    internal sealed record CharacterBuffEffectExecutionQueueItem(
        TriggerContext Context,
        ICharacterBuffEffect Effect) : EffectQueueItem(Context)
    {
        public override EffectResult Execute(IEffectQueueContext queue)
        {
            var commands = EffectDataResolver.ResolveCharacterBuffEffect(Context, Effect);
            queue.Enqueue(Context, commands, EffectQueuePosition.Immediate);
            return EffectResult.Empty;
        }
    }

    internal sealed record CardBuffEffectExecutionQueueItem(
        TriggerContext Context,
        ICardBuffEffect Effect) : EffectQueueItem(Context)
    {
        public override EffectResult Execute(IEffectQueueContext queue)
        {
            var commands = EffectDataResolver.ResolveCardBuffEffect(Context, Effect);
            queue.Enqueue(Context, commands, EffectQueuePosition.Immediate);
            return EffectResult.Empty;
        }
    }

}
