using System;
using System.Collections.Generic;
using System.Linq;
using MortalGame.GameData;
using MortalGame.GameModel;
using MortalGame.Presenter;
using NUnit.Framework;
using Optional;
using UniRx;

namespace MortalGame.Tests
{
    public class BuffExpirationPipelineTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void Expiration_RemovesBeforeCapacityCalculation_WithoutFakeResourceEffects(bool playerBuff)
        {
            var built = new GameplayManagerTestBuilder().Build();
            var player = _PlayerBuff(new TurnLifeTimePlayerBuffEntity(1), new IPlayerBuffPropertyEntity[]
            {
                new MaxHealthPlayerBuffPropertyEntity(new ConstInteger { Value = 30 }),
                new MaxEnergyPlayerBuffPropertyEntity(new ConstInteger { Value = 4 })
            });
            var character = _CharacterBuff(new TurnLifeTimeCharacterBuffEntity(1), new[]
            {
                new MaxHealthPropertyCharacterBuffEntity(new ConstInteger { Value = 30 })
            });
            if (playerBuff) built.Ally.BuffManager.AddBuff(player);
            else built.Ally.MainCharacter.BuffManager.AddBuff(character);
            _Observe(built, GameTiming.BeforeTurnEnd);
            built.Ally.MainCharacter.HealthManager.GetHeal(30, default);
            built.Ally.MainCharacter.HealthManager.GetShield(130, default);
            built.Ally.EnergyManager.GainEnergy(7);

            var events = _Observe(built, GameTiming.AfterTurnEnd);

            Assert.That(built.Ally.BuffManager.Buffs, Is.Empty);
            Assert.That(built.Ally.MainCharacter.BuffManager.Buffs, Is.Empty);
            Assert.That(built.Ally.MainCharacter.MaxHealth, Is.EqualTo(100));
            Assert.That(built.Ally.MainCharacter.CurrentHealth, Is.EqualTo(100));
            Assert.That(built.Ally.MainCharacter.CurrentShield, Is.EqualTo(100));
            Assert.That(built.Ally.CurrentEnergy, Is.EqualTo(3));
            Assert.That(events.Count(evt => evt is RemovePlayerBuffEvent or RemoveCharacterBuffEvent), Is.EqualTo(1));
            Assert.That(events.OfType<GeneralUpdateEvent>().SelectMany(evt => evt.PlayerBuffInfos), Is.Empty);
            Assert.That(events.OfType<GeneralUpdateEvent>().SelectMany(evt => evt.CharacterBuffInfos), Is.Empty);
            Assert.That(events.Any(evt => evt is HealthEvent or GainEnergyEvent or LoseEnergyEvent), Is.False);
            Assert.That(_Observe(built, GameTiming.AfterTurnEnd)
                .Any(evt => evt is RemovePlayerBuffEvent or RemoveCharacterBuffEvent), Is.False);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Expiration_FinalReactionUsesCapturedSource_AndFollowingTimingHasNoReaction(bool playerBuff)
        {
            var playerData = BuffTestBuilder.CreatePlayerBuffData(BuffTestBuilder.PlayerBuffId,
                GameTiming.AfterTurnEnd, new ConditionalPlayerBuffEffect
                {
                    Conditions = { new ConstCondition { Value = true } },
                    Effect = new DamageEffect
                    {
                        Type = DamageType.Effective,
                        Targets = new CharactersOfPlayer { Player = new ReactionOwnerPlayer() },
                        Value = new PlayerBuffIntegerProperty
                        {
                            PlayerBuff = new TriggeredPlayerBuff(),
                            Property = PlayerBuffIntegerProperty.PlayerBuffIntegerValueType.Level
                        }
                    }
                });
            var characterData = BuffTestBuilder.CreateCharacterBuffData(BuffTestBuilder.CharacterBuffId,
                GameTiming.AfterTurnEnd, new ConditionalCharacterBuffEffect
                {
                    Conditions = new[] { new ConstCondition { Value = true } },
                    Effect = new DamageEffect
                    {
                        Type = DamageType.Effective,
                        Targets = new SingleCharacterCollection { Target = new TriggeredCharacter() },
                        Value = new CharacterBuffIntegerProperty
                        {
                            CharacterBuff = new TriggeredCharacterBuff(),
                            Property = CharacterBuffIntegerProperty.CharacterBuffIntegerValueType.Level
                        }
                    }
                });
            var built = new GameplayManagerTestBuilder().WithPlayerBuff(playerData)
                .WithCharacterBuff(characterData).Build();
            if (playerBuff) built.Ally.BuffManager.AddBuff(_PlayerBuff(new TurnLifeTimePlayerBuffEntity(1), level: 3));
            else built.Ally.MainCharacter.BuffManager.AddBuff(_CharacterBuff(new TurnLifeTimeCharacterBuffEntity(1), level: 3));

            var events = built.Manager.TriggerTiming(GameTiming.AfterTurnEnd, SystemSource.Instance).ToArray();

            Assert.That(built.Ally.MainCharacter.CurrentHealth, Is.EqualTo(97));
            Assert.That(events.OfType<DamageEvent>().Single().TakeDamageResult.DamagePoint, Is.EqualTo(3));
            Assert.That(Array.FindIndex(events, evt => evt is RemovePlayerBuffEvent or RemoveCharacterBuffEvent),
                Is.LessThan(Array.FindIndex(events, evt => evt is DamageEvent)));
            Assert.That(built.Manager.TriggerTiming(GameTiming.AfterTurnEnd, SystemSource.Instance)
                .OfType<DamageEvent>(), Is.Empty);
            Assert.That(built.Ally.MainCharacter.CurrentHealth, Is.EqualTo(97));
        }

        [Test]
        public void CapturedReaction_RemovalByEarlierReaction_DoesNotCancelQueuedEffect()
        {
            var removing = BuffTestBuilder.CreatePlayerBuffData("removing", GameTiming.BeforeTurnEnd,
                new ConditionalPlayerBuffEffect
                {
                    Conditions = { new ConstCondition { Value = true } },
                    Effect = new RemovePlayerBuffEffect
                    {
                        BuffId = BuffTestBuilder.PlayerBuffId,
                        Targets = new SinglePlayerCollection { Target = new ReactionOwnerPlayer() }
                    }
                });
            var damaging = BuffTestBuilder.CreatePlayerBuffData(BuffTestBuilder.PlayerBuffId, GameTiming.BeforeTurnEnd,
                new ConditionalPlayerBuffEffect
                {
                    Conditions = { new ConstCondition { Value = true } },
                    Effect = new DamageEffect
                    {
                        Type = DamageType.Effective,
                        Targets = new CharactersOfPlayer { Player = new ReactionOwnerPlayer() },
                        Value = new ConstInteger { Value = 5 }
                    }
                });
            var built = new GameplayManagerTestBuilder().WithPlayerBuff(removing).WithPlayerBuff(damaging).Build();
            built.Ally.BuffManager.AddBuff(BuffTestBuilder.CreatePlayerBuff("removing"));
            var buff = BuffTestBuilder.CreatePlayerBuff();
            built.Ally.BuffManager.AddBuff(buff);

            var events = built.Manager.TriggerTiming(GameTiming.BeforeTurnEnd, SystemSource.Instance).ToArray();

            Assert.That(built.Ally.BuffManager.Buffs.Contains(buff), Is.False);
            Assert.That(built.Ally.MainCharacter.CurrentHealth, Is.EqualTo(95));
            Assert.That(events.OfType<RemovePlayerBuffEvent>().Count(), Is.EqualTo(1));
            Assert.That(events.OfType<DamageEvent>().Count(), Is.EqualTo(1));
            Assert.That(built.Manager.TriggerTiming(GameTiming.BeforeTurnEnd, SystemSource.Instance).OfType<DamageEvent>(), Is.Empty);
        }

        [Test]
        public void ZeroLevelBuffs_RemainUntilExpiration_AndSameIdCanStartNewLifetime()
        {
            var built = new GameplayManagerTestBuilder().Build();
            var player = _PlayerBuff(new TurnLifeTimePlayerBuffEntity(1), level: 0);
            var character = _CharacterBuff(new TurnLifeTimeCharacterBuffEntity(1), level: 0);
            built.Ally.BuffManager.AddBuff(player);
            built.Ally.MainCharacter.BuffManager.AddBuff(character);
            _Observe(built, GameTiming.BeforeTurnEnd);
            Assert.That(built.Ally.BuffManager.Buffs.Single(), Is.SameAs(player));
            Assert.That(built.Ally.MainCharacter.BuffManager.Buffs.Single(), Is.SameAs(character));
            _Observe(built, GameTiming.AfterTurnEnd);

            var renewedPlayer = _PlayerBuff(new TurnLifeTimePlayerBuffEntity(2));
            var renewedCharacter = _CharacterBuff(new TurnLifeTimeCharacterBuffEntity(2));
            built.Ally.BuffManager.AddBuff(renewedPlayer);
            built.Ally.MainCharacter.BuffManager.AddBuff(renewedCharacter);
            _Observe(built, GameTiming.AfterTurnEnd);
            Assert.That(built.Ally.BuffManager.Buffs.Single(), Is.SameAs(renewedPlayer));
            Assert.That(built.Ally.MainCharacter.BuffManager.Buffs.Single(), Is.SameAs(renewedCharacter));
            _Observe(built, GameTiming.AfterTurnEnd);
            Assert.That(built.Ally.BuffManager.Buffs, Is.Empty);
            Assert.That(built.Ally.MainCharacter.BuffManager.Buffs, Is.Empty);
        }

        [Test]
        public void ExpiredTarget_QueuedRemoveAndModify_AreNoOpAndDoNotTouchReplacement()
        {
            var built = new GameplayManagerTestBuilder().Build();
            var buff = _PlayerBuff(new TurnLifeTimePlayerBuffEntity(1));
            built.Ally.BuffManager.AddBuff(buff);
            _Observe(built, GameTiming.AfterTurnEnd);
            var context = _Context(built, GameTiming.BeforeTurnEnd);
            var result = built.Manager.RunEffectBatch(new EffectQueueItem[]
            {
                new EffectCommandQueueItem(context, new RemovePlayerBuffEffectCommand(built.Ally, buff)),
                new EffectCommandQueueItem(context, new ModifyPlayerBuffLevelEffectCommand(built.Ally, buff.PlayerBuffDataId, 1))
            });
            Assert.That(result.Events, Is.Empty);
            Assert.That(result.Actions, Is.Empty);

            var replacement = _PlayerBuff(new TurnLifeTimePlayerBuffEntity(2));
            built.Ally.BuffManager.AddBuff(replacement);
            result = built.Manager.RunEffectBatch(new[]
            {
                new EffectCommandQueueItem(context, new RemovePlayerBuffEffectCommand(built.Ally, buff))
            });
            Assert.That(result.Events, Is.Empty);
            Assert.That(built.Ally.BuffManager.Buffs.Single(), Is.SameAs(replacement));
        }

        [Test]
        public void ManualRemoval_BeforeExpiration_DoesNotEmitAnotherRemovalAtTurnEnd()
        {
            var built = new GameplayManagerTestBuilder().Build();
            var buff = _PlayerBuff(new TurnLifeTimePlayerBuffEntity(1));
            built.Ally.BuffManager.AddBuff(buff);
            var context = _Context(built, GameTiming.BeforeTurnEnd);
            var result = built.Manager.RunEffectBatch(new[]
            {
                new EffectCommandQueueItem(context, new RemovePlayerBuffEffectCommand(built.Ally, buff)),
                new EffectCommandQueueItem(context, new RemovePlayerBuffEffectCommand(built.Ally, buff))
            });
            Assert.That(result.Events.OfType<RemovePlayerBuffEvent>().Count(), Is.EqualTo(1));
            Assert.That(_Observe(built, GameTiming.AfterTurnEnd).OfType<RemovePlayerBuffEvent>(), Is.Empty);
        }

        [Test]
        public void Expiration_RefreshesCardPowerSnapshotWithoutCardBuffMutation()
        {
            var data = CardTestBuilder.CreateCardData();
            data.Power = 10;
            var built = new GameplayManagerTestBuilder().WithCard(data).Build();
            var card = CardTestBuilder.CreateCard(built.ContextManager.CardLibrary);
            built.Ally.CardManager.HandCard.AddCard(card);
            var buff = _PlayerBuff(new TurnLifeTimePlayerBuffEntity(1), new[]
            {
                new AllCardPowerPlayerBuffPropertyEntity(new ConstInteger { Value = 7 })
            });
            built.Ally.BuffManager.AddBuff(buff);
            Assert.That(card.ToInfo(built.Manager).Power.ValueOr(-1), Is.EqualTo(17));
            var added = _Observe(built, GameTiming.BeforeTurnEnd);
            Assert.That(added.OfType<GeneralUpdateEvent>().SelectMany(evt => evt.CardInfos).Single()
                .Power.ValueOr(-1), Is.EqualTo(17));

            var events = _Observe(built, GameTiming.AfterTurnEnd);

            var info = events.OfType<GeneralUpdateEvent>().SelectMany(evt => evt.CardInfos).Single();
            Assert.That(info.Power.ValueOr(-1), Is.EqualTo(10));
            Assert.That(new PlayerBuffById
            {
                BuffId = buff.PlayerBuffDataId,
                PlayerBuffs = new PlayerBuffsOfPlayer { Player = new PlayerByFaction { Faction = Faction.Ally } }
            }.Eval(_Context(built, GameTiming.BeforeTurnEnd)).HasValue, Is.False);
        }

        [Test]
        public void AlreadyExpiredAddition_IsNoOpWithoutContradictoryAddAndRemoveEvents()
        {
            var built = new GameplayManagerTestBuilder().Build();
            var context = _Context(built, GameTiming.BeforeTurnEnd);
            var result = built.Manager.RunEffectBatch(new[]
            {
                new EffectCommandQueueItem(context,
                    new AddPlayerBuffEffectCommand(built.Ally, _PlayerBuff(new TurnLifeTimePlayerBuffEntity(0))))
            });
            Assert.That(built.Ally.BuffManager.Buffs, Is.Empty);
            Assert.That(result.Events, Is.Empty);
            Assert.That(result.Actions, Is.Empty);
        }

        [Test]
        public void RemovalInfo_ClearsViewModelAndCompletesSubscriptions()
        {
            var built = new GameplayManagerTestBuilder().Build();
            var player = _PlayerBuff(new TurnLifeTimePlayerBuffEntity(1));
            var character = _CharacterBuff(new TurnLifeTimeCharacterBuffEntity(1));
            built.Ally.BuffManager.AddBuff(player);
            built.Ally.MainCharacter.BuffManager.AddBuff(character);
            var model = new GameViewModel();
            model.UpdatePlayerBuffInfo(player.ToInfo(built.Manager));
            model.UpdateCharacterBuffInfo(character.ToInfo(built.Manager));
            var playerCompleted = false;
            var characterCompleted = false;
            using var playerSubscription = model.ObservablePlayerBuffInfo(player.Identity).ValueOr(default(IReadOnlyReactiveProperty<PlayerBuffInfo>))
                .Subscribe(_ => { }, () => playerCompleted = true);
            using var characterSubscription = model.ObservableCharacterBuffInfo(character.Identity).ValueOr(default(IReadOnlyReactiveProperty<CharacterBuffInfo>))
                .Subscribe(_ => { }, () => characterCompleted = true);

            var events = _Observe(built, GameTiming.AfterTurnEnd);
            model.RemovePlayerBuffInfo(events.OfType<RemovePlayerBuffEvent>().Single().Buff.Identity);
            var removed = events.OfType<RemoveCharacterBuffEvent>().Single();
            Assert.That(removed.CharacterIdentity, Is.EqualTo(built.Ally.MainCharacter.Identity));
            model.RemoveCharacterBuffInfo(removed.Buff.Identity);

            Assert.That(model.ObservablePlayerBuffInfo(player.Identity).HasValue, Is.False);
            Assert.That(model.ObservableCharacterBuffInfo(character.Identity).HasValue, Is.False);
            Assert.That(playerCompleted, Is.True);
            Assert.That(characterCompleted, Is.True);
            Assert.DoesNotThrow(() => model.RemovePlayerBuffInfo(player.Identity));
            Assert.DoesNotThrow(() => model.RemoveCharacterBuffInfo(character.Identity));
        }

        private static PlayerBuffEntity _PlayerBuff(IPlayerBuffLifeTimeEntity lifetime,
            IEnumerable<IPlayerBuffPropertyEntity> properties = null, int level = 1)
            => new PlayerBuffEntity(BuffTestBuilder.PlayerBuffId, Guid.NewGuid(), level, 99,
                Option.None<IPlayerEntity>(), properties ?? Array.Empty<IPlayerBuffPropertyEntity>(), lifetime,
                new Dictionary<string, IReactionSessionEntity>());

        private static CharacterBuffEntity _CharacterBuff(ICharacterBuffLifeTimeEntity lifetime,
            IEnumerable<ICharacterBuffPropertyEntity> properties = null, int level = 1)
            => new CharacterBuffEntity(BuffTestBuilder.CharacterBuffId, Guid.NewGuid(), level,
                Option.None<IPlayerEntity>(), properties ?? Array.Empty<ICharacterBuffPropertyEntity>(), lifetime,
                new Dictionary<string, IReactionSessionEntity>());

        private static TriggerContext _Context(BuiltGameplay built, GameTiming timing)
            => new TriggerContext(built.Manager, new PlayerTrigger(built.Ally), new UpdateTimingAction(timing, SystemSource.Instance));

        private static IGameEvent[] _Observe(BuiltGameplay built, GameTiming timing)
            => built.Manager.ObserveRootAction(_Context(built, timing).Action).ToArray();
    }
}
