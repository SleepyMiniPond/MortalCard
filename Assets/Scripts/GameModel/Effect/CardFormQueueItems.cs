using System;
using MortalGame.Exceptions;
using MortalGame.GameData;

namespace MortalGame.GameModel
{
    internal sealed record SelfTransformQueueItem(
        GameplayManager Manager,
        ICardEntity Card,
        UpdateTimingAction TimingAction) : EffectQueueItem((TriggerContext)null)
    {
        public override EffectResult Execute(IEffectQueueContext queue)
        {
            if (Card.OverrideFormState.HasValue)
            {
                return EffectResult.Empty;
            }

            var ruleContext = new CardFormRuleContext(
                Manager,
                Card,
                TimingAction);
            var operation = CardTransformRuleEvaluator.Evaluate(
                TimingAction.Timing,
                ruleContext);
            if (!operation.TryGetValue(out var formOperation))
            {
                return EffectResult.Empty;
            }

            var operationResult = formOperation switch
            {
                ApplyCardFormOperation apply => Card.TryApplySelfForm(
                    apply.TransformKey,
                    apply.TargetCardDataId,
                    apply.Persistence),
                RevertCardFormOperation revert => Card.TryRevertSelfForm(
                    revert.TransformKey),
                _ => throw new UnsupportedInputTypeException(typeof(SelfTransformQueueItem), formOperation.GetType())
            };

            if (!operationResult.IsSuccess ||
                operationResult.BeforeCardDataId == operationResult.AfterCardDataId)
            {
                return EffectResult.Empty;
            }

            var cause = operationResult.Status switch
            {
                CardFormOperationStatus.Applied => CardFormChangeCause.SelfTransformApplied,
                CardFormOperationStatus.Reverted => CardFormChangeCause.SelfTransformReverted,
                _ => throw new InvalidSuccessfulCardFormStatusException(operationResult.Status)
            };
            var formChangedEvent = CardFormChangedDispatch.Enqueue(
                new TriggerContext(Manager, new CardTrigger(Card), TimingAction),
                Card,
                operationResult,
                cause,
                queue);
            return new EffectResult(
                Array.Empty<BaseResultAction>(),
                new IGameEvent[] { formChangedEvent });
        }

    }

    internal sealed record RemoveCardFormOverrideQueueItem(
        GameplayManager Manager,
        ICardEntity Card,
        CardFormOverrideState State,
        UpdateTimingAction TimingAction) : EffectQueueItem((TriggerContext)null)
    {
        public override EffectResult Execute(IEffectQueueContext queue)
        {
            var operationResult = Card.TryRemoveOverrideForm(State.Identity);
            if (!operationResult.IsSuccess ||
                operationResult.BeforeCardDataId == operationResult.AfterCardDataId)
            {
                return EffectResult.Empty;
            }

            var formChangedEvent = CardFormChangedDispatch.Enqueue(
                new TriggerContext(Manager, new CardTrigger(Card), TimingAction),
                Card,
                operationResult,
                CardFormChangeCause.OverrideRemoved,
                queue);
            return new EffectResult(
                Array.Empty<BaseResultAction>(),
                new IGameEvent[] { formChangedEvent });
        }
    }

    internal static class CardFormChangedDispatch
    {
        internal static CardFormChangedEvent Enqueue(
            TriggerContext context,
            ICardEntity card,
            CardFormOperationResult operation,
            CardFormChangeCause cause,
            IEffectQueueContext queue)
        {
            var source = new CardFormChangedSource(
                card,
                operation.BeforeCardDataId,
                operation.AfterCardDataId,
                operation.TransformKey,
                cause);
            var action = new CardFormChangedAction(source);
            var formChangedContext = context with
            {
                Triggered = new CardTrigger(card),
                Action = action
            };
            var cardInfo = CardInfo.Create(card, formChangedContext);
            queue.Enqueue(
                CardTriggeredEffectDispatch.CreateFormChangedItems(formChangedContext, card),
                EffectQueuePosition.Immediate);
            return new CardFormChangedEvent(
                card.Identity,
                operation.BeforeCardDataId,
                operation.AfterCardDataId,
                operation.TransformKey,
                cause,
                cardInfo);
        }
    }

    internal sealed record CardTriggeredEffectQueueItem(
        TriggerContext Context,
        ICardEffect Effect) : EffectQueueItem(Context)
    {
        public override EffectResult Execute(IEffectQueueContext queue)
        {
            var commands = EffectDataResolver.ResolveCardEffect(Context, Effect);
            queue.Enqueue(Context, commands, EffectQueuePosition.Immediate);
            return EffectResult.Empty;
        }
    }
}
