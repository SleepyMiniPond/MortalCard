using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using MortalGame.GameData;
using MortalGame.GameModel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MortalGame.Tests.CardTransformation
{
    public sealed class FormChangedLifecycleTests
    {
        private const string OverrideId = "lifecycle-override";
        private const string SecondOverrideId = "lifecycle-second-override";
        private const string BuffId = "lifecycle-buff";

        [TestCase(CardFormChangeCause.SelfTransformApplied)]
        [TestCase(CardFormChangeCause.SelfTransformReverted)]
        [TestCase(CardFormChangeCause.OverrideApplied)]
        [TestCase(CardFormChangeCause.OverrideRemoved)]
        public void FormChange_DispatchesEffectiveDataThenBuffBeforeTailWithOriginalContext(
            CardFormChangeCause cause)
        {
            var contexts = new List<TriggerContext>();
            var baseData = _Card(CardTransformationTestBuilder.BaseCardId);
            var alternateData = _Card(CardTransformationTestBuilder.AlternateCardId);
            var overrideData = new OverrideCardData { ID = OverrideId };
            foreach (var data in new CardData[] { baseData, alternateData, overrideData })
                data.TriggeredEffects[CardTriggeredTiming.FormChanged] = new[]
                {
                    new ConditionalCardEffect
                    {
                        Conditions = { new CaptureCondition(contexts) },
                        Effect = _Energy(1)
                    }
                };
            baseData.TransformRules.Add(new CardTransformRule
            {
                RuleId = "stance",
                TransformKey = "stance",
                Timing = GameTiming.BeforeTurnEnd,
                Operation = cause == CardFormChangeCause.SelfTransformReverted
                    ? new RevertCardTransformOperationData()
                    : new ApplyCardTransformOperationData
                    {
                        TargetCardDataId = alternateData.ID,
                        Persistence = CardFormPersistence.BattleOnly
                    }
            });
            var built = new CardTransformationTestBuilder()
                .WithCard(baseData).WithCard(alternateData).WithCard(overrideData)
                .WithCardBuff(_Buff(new CaptureCondition(contexts)))
                .Build();
            built.Gameplay.Ally.CardManager.HandCard.AddCard(built.Card);
            _AddBuff(built);
            if (cause is CardFormChangeCause.SelfTransformReverted or CardFormChangeCause.OverrideRemoved)
                built.Card.TryApplySelfForm("stance", alternateData.ID, CardFormPersistence.BattleOnly);
            if (cause == CardFormChangeCause.OverrideRemoved)
            {
                _ApplyDirect(built, OverrideId);
                // 被丟棄的 Override Buff 不可加入還原後的派送名單。
                _AddBuff(built);
            }

            EffectQueueItem item = cause switch
            {
                CardFormChangeCause.OverrideApplied => new EffectCommandQueueItem(
                    built.Context, _OverrideCommand(built.Card, OverrideId)),
                CardFormChangeCause.OverrideRemoved => new RemoveCardFormOverrideQueueItem(
                    built.Gameplay.Manager, built.Card, built.Card.OverrideFormState.ValueOr(() => null),
                    (UpdateTimingAction)built.Context.Action),
                _ => new SelfTransformQueueItem(built.Gameplay.Manager, built.Card,
                    (UpdateTimingAction)built.Context.Action)
            };
            var runner = new EffectQueueRunner(built.Gameplay.ContextManager);
            runner.Enqueue(item);
            runner.Enqueue(built.Context, new EffectCommandSet(new IEffectCommand[]
            {
                new GainEnergyEffectCommand(built.Gameplay.Ally, 5)
            }));
            var result = runner.RunToCompletion();

            var expectedId = cause switch
            {
                CardFormChangeCause.OverrideApplied => OverrideId,
                CardFormChangeCause.SelfTransformReverted => baseData.ID,
                _ => alternateData.ID
            };
            var hasBuff = cause != CardFormChangeCause.OverrideApplied;
            var changed = result.Events.OfType<CardFormChangedEvent>().Single();
            Assert.That(changed.Cause, Is.EqualTo(cause));
            Assert.That(changed.AfterCardDataId, Is.EqualTo(expectedId));
            Assert.That(changed.CardInfo.CardDataID, Is.EqualTo(expectedId));
            var orderedEvents = result.Events.Where(e => e is CardFormChangedEvent or GainEnergyEvent).ToArray();
            Assert.That(orderedEvents[0], Is.SameAs(changed));
            Assert.That(orderedEvents.OfType<GainEnergyEvent>().Select(e => e.GainEnergyResult.EnergyPoint),
                Is.EqualTo(hasBuff ? new[] { 1, 2, 5 } : new[] { 1, 5 }));
            Assert.That(contexts, Has.Count.EqualTo(hasBuff ? 2 : 1));
            Assert.That(contexts[0].Triggered, Is.TypeOf<CardTrigger>());
            if (hasBuff)
                Assert.That(contexts[1].Triggered, Is.TypeOf<CardBuffTrigger>());
            foreach (var context in contexts)
            {
                var action = context.Action as CardFormChangedAction;
                Assert.That(action, Is.Not.Null);
                Assert.That(action.CardFormChangedSource.Card, Is.SameAs(built.Card));
                Assert.That(action.CardFormChangedSource.Cause, Is.EqualTo(cause));
                Assert.That(action.CardFormChangedSource.AfterCardDataId, Is.EqualTo(expectedId));
                Assert.That(context.ReactionOriginAction, Is.SameAs(built.Context.Action));
                Assert.That(context.ReactionOriginTiming.ValueOr(GameTiming.None),
                    Is.EqualTo(GameTiming.BeforeTurnEnd));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FormChange_BuffMembershipAndConditionsAreSnapshottedBeforeDataEffects(bool remove)
        {
            var alternate = _Card(CardTransformationTestBuilder.AlternateCardId);
            ICardEffect mutation = remove
                ? new RemoveCardBuffEffect
                {
                    TargetCards = new SingleCardCollection { TargetCard = new TriggeredCard() }, BuffId = BuffId
                }
                : new AddCardBuffEffect
                {
                    TargetCards = new SingleCardCollection { TargetCard = new TriggeredCard() },
                    AddCardBuffDatas = { new AddCardBuffData
                    {
                        CardBuffId = BuffId, Level = new ConstInteger { Value = 1 }
                    } }
                };
            alternate.TriggeredEffects[CardTriggeredTiming.FormChanged] = new[]
            {
                new ConditionalCardEffect { Effect = mutation },
                new ConditionalCardEffect { Effect = _Energy(1) }
            };
            var contexts = new List<TriggerContext>();
            var built = new CardTransformationTestBuilder().WithCard(alternate)
                .WithCardBuff(_Buff(new CaptureCondition(contexts))).Build();
            built.Gameplay.Ally.CardManager.HandCard.AddCard(built.Card);
            if (remove) _AddBuff(built);
            var operation = built.Card.TryApplySelfForm("stance", alternate.ID, CardFormPersistence.BattleOnly);
            var runner = new EffectQueueRunner(built.Gameplay.ContextManager);
            CardFormChangedDispatch.Enqueue(built.Context, built.Card, operation,
                CardFormChangeCause.SelfTransformApplied, runner);

            runner.RunToCompletion();

            Assert.That(built.Gameplay.Ally.CurrentEnergy, Is.EqualTo(remove ? 3 : 1));
            Assert.That(contexts, Has.Count.EqualTo(remove ? 1 : 0));
            Assert.That(built.Card.BuffManager.Buffs.Any(b => b.CardBuffDataID == BuffId), Is.EqualTo(!remove));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ApplyOverride_SameDefinitionOrNoOp_DoesNotDispatchAgain(bool sameKey)
        {
            var data = new OverrideCardData { ID = OverrideId };
            data.TriggeredEffects[CardTriggeredTiming.FormChanged] = new[]
            {
                new ConditionalCardEffect { Effect = _Energy(1) }
            };
            var built = new CardTransformationTestBuilder().WithCard(data).Build();
            built.Gameplay.Ally.CardManager.HandCard.AddCard(built.Card);
            _ApplyDirect(built, OverrideId);
            var runner = new EffectQueueRunner(built.Gameplay.ContextManager);
            var command = _OverrideCommand(built.Card, OverrideId) with
            {
                OverrideKey = sameKey ? OverrideId : "replacement"
            };
            runner.Enqueue(built.Context, new EffectCommandSet(new[] { command }));

            var result = runner.RunToCompletion();

            Assert.That(result.Events.OfType<CardFormChangedEvent>(), Is.Empty);
            Assert.That(result.Events.OfType<GainEnergyEvent>(), Is.Empty);
            Assert.That(built.Gameplay.Ally.CurrentEnergy, Is.Zero);
            Assert.That(result.Actions.OfType<ApplyCardFormOverrideResultAction>().Count(), Is.EqualTo(sameKey ? 0 : 1));
        }

        [Test]
        public void RevertSelfForm_WithBaseDefinitionAlreadyEffective_DoesNotDispatch()
        {
            var data = _Card(CardTransformationTestBuilder.BaseCardId);
            data.TransformRules.Add(new CardTransformRule
            {
                RuleId = "revert", TransformKey = "stance", Timing = GameTiming.BeforeTurnEnd,
                Operation = new RevertCardTransformOperationData()
            });
            data.TriggeredEffects[CardTriggeredTiming.FormChanged] = new[]
            {
                new ConditionalCardEffect { Effect = _Energy(1) }
            };
            var built = new CardTransformationTestBuilder().WithCard(data)
                .WithCardBuff(_Buff(new ConstCondition { Value = true })).Build();
            built.Gameplay.Ally.CardManager.HandCard.AddCard(built.Card);
            _AddBuff(built);
            built.Card.TryApplySelfForm("stance", CardTransformationTestBuilder.AlternateCardId, CardFormPersistence.BattleOnly);
            built.Card.TryApplySelfForm("stance", data.ID, CardFormPersistence.BattleOnly);

            var events = built.Gameplay.Manager.TriggerTiming(GameTiming.BeforeTurnEnd, SystemSource.Instance).ToArray();

            Assert.That(built.Card.SelfFormState.HasValue, Is.False);
            Assert.That(events.OfType<CardFormChangedEvent>(), Is.Empty);
            Assert.That(events.OfType<GainEnergyEvent>(), Is.Empty);
            Assert.That(built.Gameplay.Ally.CurrentEnergy, Is.Zero);
        }

        [Test]
        public void RemoveOverride_StaleState_DoesNotDispatchOrRemoveReplacement()
        {
            var built = new CardTransformationTestBuilder()
                .WithCard(new OverrideCardData { ID = OverrideId })
                .WithCard(new OverrideCardData { ID = SecondOverrideId }).Build();
            _ApplyDirect(built, OverrideId);
            var stale = built.Card.OverrideFormState.ValueOr(() => null);
            _ApplyDirect(built, SecondOverrideId);
            var runner = new EffectQueueRunner(built.Gameplay.ContextManager);
            runner.Enqueue(new RemoveCardFormOverrideQueueItem(built.Gameplay.Manager,
                built.Card, stale, (UpdateTimingAction)built.Context.Action));

            var result = runner.RunToCompletion();

            Assert.That(result.Events, Is.Empty);
            Assert.That(built.Card.CardDataId, Is.EqualTo(SecondOverrideId));
        }

        [Test]
        public void ChainedOverride_PreservesDataSnapshotAndUsesOriginalQueueBudget()
        {
            var first = new OverrideCardData { ID = OverrideId };
            var second = new OverrideCardData { ID = SecondOverrideId };
            first.TriggeredEffects[CardTriggeredTiming.FormChanged] = new[]
            {
                new ConditionalCardEffect { Effect = _OverrideEffect(SecondOverrideId) },
                new ConditionalCardEffect { Effect = _Energy(1) }
            };
            second.TriggeredEffects[CardTriggeredTiming.FormChanged] = new[]
            {
                new ConditionalCardEffect { Effect = _Energy(2) }
            };
            var built = new CardTransformationTestBuilder().WithCard(first).WithCard(second).Build();
            built.Gameplay.Ally.CardManager.HandCard.AddCard(built.Card);
            var runner = new EffectQueueRunner(built.Gameplay.ContextManager);
            runner.Enqueue(built.Context, new EffectCommandSet(new[] { _OverrideCommand(built.Card, OverrideId) }));

            var result = runner.RunToCompletion();

            Assert.That(result.Events.OfType<CardFormChangedEvent>().Select(e => e.AfterCardDataId),
                Is.EqualTo(new[] { OverrideId, SecondOverrideId }));
            Assert.That(result.Events.OfType<GainEnergyEvent>().Select(e => e.Info.CurrentEnergy),
                Is.EqualTo(new[] { 2, 3 }));
            Assert.That(result.Events.OfType<CardFormChangedEvent>().First().CardInfo.CardDataID, Is.EqualTo(OverrideId));
            Assert.That(runner.ProcessedItemCount, Is.EqualTo(7));

            // 循環變形必須由同一 ExecutionScope 中止，不得另開 Runner 重設預算。
            second.TriggeredEffects[CardTriggeredTiming.FormChanged] = new[]
            {
                new ConditionalCardEffect { Effect = _OverrideEffect(OverrideId) }
            };
            var scope = new EffectQueueExecutionScope(12);
            var limited = new EffectQueueRunner(built.Gameplay.ContextManager, scope, _ => { }, CancellationToken.None);
            limited.Enqueue(built.Context, new EffectCommandSet(new[] { _OverrideCommand(built.Card, OverrideId) }));
            LogAssert.Expect(LogType.Error, new Regex("\\[EffectQueueRunner\\].*Budget=12"));
            limited.RunToCompletion();
            Assert.That(limited.IsHalted, Is.True);
            Assert.That(limited.ProcessedItemCount, Is.EqualTo(12));
            Assert.That(limited.PendingItemCount, Is.GreaterThan(0));
            Assert.That(limited.HaltDiagnostic.TriggerPath, Does.Contain(nameof(CardTriggeredEffectQueueItem)));
        }

        private static StandardCardData _Card(string id) =>
            CardTransformationTestBuilder.CreateCardData(id, cost: 0, power: 0);

        private static GainEnergyEffect _Energy(int value) => new()
        {
            Targets = new SinglePlayerCollection { Target = new CardOwner { Card = new TriggeredCard() } },
            Value = new ConstInteger { Value = value }
        };

        private static CardBuffData _Buff(ICondition condition) => new()
        {
            ID = BuffId,
            LifeTimeData = new AlwaysLifeTimeCardBuffData(),
            Effects = new Dictionary<CardTriggeredTiming, ConditionalCardBuffEffect[]>
            {
                [CardTriggeredTiming.FormChanged] = new[]
                {
                    new ConditionalCardBuffEffect { Conditions = { condition }, Effect = _Energy(2) }
                }
            }
        };

        private static void _AddBuff(BuiltCardTransformationTest built) => built.Card.BuffManager.AddBuff(
            BuffTestBuilder.CreateCardBuff(built.Context, built.Gameplay.ContextManager.CardBuffLibrary, BuffId));

        private static void _ApplyDirect(BuiltCardTransformationTest built, string id) =>
            built.Card.TryApplyOverrideForm(id, id, SystemSource.Instance,
                Array.Empty<CardFormOverrideReleaseRule>(), new Dictionary<string, IReactionSessionEntity>());

        private static ApplyCardFormOverrideEffectCommand _OverrideCommand(ICardEntity card, string id) =>
            new(card, id, id, Array.Empty<CardFormOverrideReleaseRule>(), new Dictionary<string, IReactionSessionData>());

        private static ApplyCardFormOverrideEffect _OverrideEffect(string id) => new()
        {
            TargetCards = new SingleCardCollection { TargetCard = new TriggeredCard() },
            OverrideKey = id, TargetCardDataId = id
        };

        private sealed class CaptureCondition : ICondition
        {
            private readonly List<TriggerContext> _contexts;
            public CaptureCondition(List<TriggerContext> contexts) => _contexts = contexts;
            public bool Eval(TriggerContext context)
            {
                _contexts.Add(context);
                return true;
            }
        }
    }
}
