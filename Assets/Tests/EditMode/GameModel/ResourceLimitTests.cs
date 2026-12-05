using System;
using System.Collections.Generic;
using System.Linq;
using MortalGame.GameData;
using MortalGame.GameModel;
using NUnit.Framework;
using Optional;

namespace MortalGame.Tests
{
    public class ResourceLimitTests
    {
        [Test]
        public void HealthMaximum_IncreaseDoesNotHeal_DecreaseClampsHealthAndShield()
        {
            var manager = new HealthManager(80, 100);
            manager.GetShield(90, default);
            Assert.That(manager.SetMaxHp(130), Is.True);
            Assert.That(manager.Hp, Is.EqualTo(80));
            Assert.That(manager.Shield, Is.EqualTo(90));
            manager.GetHeal(50, default);
            manager.GetShield(40, default);
            manager.SetMaxHp(100);
            Assert.That(manager.Hp, Is.EqualTo(100));
            Assert.That(manager.Shield, Is.EqualTo(100));
            Assert.That(manager.BaseMaxHp, Is.EqualTo(100));
            Assert.That(manager.SetMaxHp(100), Is.False);
        }

        [Test]
        public void EnergyMaximum_IncreaseDoesNotRecover_DecreaseClampsCurrentEnergy()
        {
            var manager = new EnergyManager(3, 5);
            manager.SetMaxEnergy(7);
            Assert.That(manager.Energy, Is.EqualTo(3));
            manager.GainEnergy(3);
            manager.SetMaxEnergy(5);
            Assert.That(manager.Energy, Is.EqualTo(5));
            Assert.That(manager.BaseMaxEnergy, Is.EqualTo(5));
            Assert.That(manager.SetMaxEnergy(5), Is.False);
            manager.SetMaxEnergy(-1);
            Assert.That(manager.ToInfo(), Is.EqualTo(new EnergyInfo(0, 0)));
        }

        [Test]
        public void Buff_AddModifyRemove_UpdatesBothLimitsWithoutFakeResourceActions()
        {
            var built = new GameplayManagerTestBuilder().Build();
            var context = _Context(built);
            var buff = _PlayerBuff("capacity", new IPlayerBuffPropertyEntity[]
            {
                new MaxHealthPlayerBuffPropertyEntity(new ConstInteger { Value = 30 }),
                new MaxEnergyPlayerBuffPropertyEntity(_PlayerLevel())
            });
            var added = _Run(built, new AddPlayerBuffEffectCommand(built.Ally, buff));
            Assert.That(built.Ally.MainCharacter.MaxHealth, Is.EqualTo(130));
            Assert.That(built.Ally.MainCharacter.CurrentHealth, Is.EqualTo(100));
            Assert.That(built.Ally.MaxEnergy, Is.EqualTo(4));
            Assert.That(built.Ally.CurrentEnergy, Is.Zero);
            var snapshot = added.Events.OfType<GeneralUpdateEvent>()
                .Select(evt => evt.Resources).First(info => info.HasValue).ValueOr(default(PlayerResourceInfo));

            _Run(built, new ModifyPlayerBuffLevelEffectCommand(built.Ally, "capacity", 2));
            Assert.That(built.Ally.MaxEnergy, Is.EqualTo(6));
            built.Ally.EnergyManager.GainEnergy(6);
            built.Ally.MainCharacter.HealthManager.GetHeal(30, default);
            built.Ally.MainCharacter.HealthManager.GetShield(130, default);

            var removed = _Run(built, new RemovePlayerBuffEffectCommand(built.Ally, buff));
            Assert.That(built.Ally.MaxEnergy, Is.EqualTo(3));
            Assert.That(built.Ally.CurrentEnergy, Is.EqualTo(3));
            Assert.That(built.Ally.MainCharacter.CurrentHealth, Is.EqualTo(100));
            Assert.That(built.Ally.MainCharacter.CurrentShield, Is.EqualTo(100));
            Assert.That(removed.Events.Any(evt => evt is HealthEvent or GainEnergyEvent or LoseEnergyEvent), Is.False);
            Assert.That(removed.Actions, Has.Count.EqualTo(1));
            Assert.That(snapshot.Energy, Is.EqualTo(new EnergyInfo(0, 4)));
            Assert.That(snapshot.Characters[0].MaxHp, Is.EqualTo(130));
            Assert.That(GameFormula.MaxEnergy(context, built.Ally).ValueOr(-1), Is.EqualTo(3));
        }

        [Test]
        public void PlayerHealthBuff_AffectsAllOwnedCharacters_CharacterBuffOnlyAffectsItsHost()
        {
            var built = new GameplayManagerTestBuilder().WithAllyCharacters(
                new CharacterParameter { NameKey = "main", CurrentHealth = 80, MaxHealth = 100 },
                new CharacterParameter { NameKey = "support", CurrentHealth = 40, MaxHealth = 50 }).Build();
            built.Ally.BuffManager.AddBuff(_PlayerBuff("party", new[]
            {
                new MaxHealthPlayerBuffPropertyEntity(new ConstInteger { Value = 30 })
            }));
            var support = built.Ally.Characters.Last();
            var data = new MaxHealthPropertyCharacterBuffData { Value = new ConstInteger { Value = 20 } };
            var property = built.ContextManager.CharacterBuffPropertyEntityFactory.Create(data);
            var buff = _CharacterBuff(new[] { property, new MaxEnergyPropertyCharacterBuffEntity() });
            support.BuffManager.AddBuff(buff);
            _Observe(built);
            Assert.That(built.Ally.MainCharacter.MaxHealth, Is.EqualTo(130));
            Assert.That(support.MaxHealth, Is.EqualTo(100));
            Assert.That(support.CurrentHealth, Is.EqualTo(40));
            Assert.That(built.Enemy.MainCharacter.MaxHealth, Is.EqualTo(100));
            Assert.That(built.Ally.MaxEnergy, Is.EqualTo(3));
            support.BuffManager.RemoveBuff(buff);
            _Observe(built);
            Assert.That(support.MaxHealth, Is.EqualTo(80));
        }

        [Test]
        public void CharacterBuff_LevelValueUsesTriggeredHost_WithoutImplicitLevelMultiplier()
        {
            var built = new GameplayManagerTestBuilder().Build();
            var level = new CharacterBuffIntegerProperty
            {
                CharacterBuff = new TriggeredCharacterBuff(),
                Property = CharacterBuffIntegerProperty.CharacterBuffIntegerValueType.Level
            };
            var buff = _CharacterBuff(new[] { new MaxHealthPropertyCharacterBuffEntity(level) });
            built.Ally.MainCharacter.BuffManager.AddBuff(buff);
            _Observe(built);
            Assert.That(built.Ally.MainCharacter.MaxHealth, Is.EqualTo(101));
            built.Ally.MainCharacter.BuffManager.ModifyBuffLevel(buff.CharacterBuffDataId, 2);
            _Observe(built);
            Assert.That(built.Ally.MainCharacter.MaxHealth, Is.EqualTo(103));
        }

        [Test]
        public void RepeatedObservation_RecomputesFromBase_AndEmitsOnlyRealMaximumChanges()
        {
            var built = new GameplayManagerTestBuilder().Build();
            built.Enemy.BuffManager.AddBuff(_PlayerBuff("enemy", new[]
            {
                new MaxHealthPlayerBuffPropertyEntity(new ConstInteger { Value = 20 })
            }));
            _Observe(built);
            for (var i = 0; i < 5; i++)
                Assert.That(_Observe(built).All(evt => !evt.Resources.HasValue), Is.True);
            Assert.That(built.Enemy.MainCharacter.MaxHealth, Is.EqualTo(120));
            Assert.That(built.Ally.MainCharacter.MaxHealth, Is.EqualTo(100));
        }

        [Test]
        public void HealthMaximum_CanReachZero_AndRestoringMaximumDoesNotRevive()
        {
            var built = new GameplayManagerTestBuilder().Build();
            var buff = _PlayerBuff("zero", new[]
            {
                new MaxHealthPlayerBuffPropertyEntity(new ConstInteger { Value = -150 })
            });
            built.Ally.MainCharacter.HealthManager.GetShield(80, default);
            _Run(built, new AddPlayerBuffEffectCommand(built.Ally, buff));
            Assert.That(built.Ally.MainCharacter.MaxHealth, Is.Zero);
            Assert.That(built.Ally.MainCharacter.CurrentHealth, Is.Zero);
            Assert.That(built.Ally.MainCharacter.CurrentShield, Is.Zero);
            Assert.That(built.Ally.IsDead, Is.True);
            _Run(built, new RemovePlayerBuffEffectCommand(built.Ally, buff));
            Assert.That(built.Ally.MainCharacter.MaxHealth, Is.EqualTo(100));
            Assert.That(built.Ally.IsDead, Is.True);
        }

        [Test]
        public void SequentialEffects_GainEnergyUsesNewMaximum_AndRemovalSnapshotKeepsOrder()
        {
            var built = new GameplayManagerTestBuilder().Build();
            var buff = _PlayerBuff("capacity", new[]
            {
                new MaxEnergyPlayerBuffPropertyEntity(new ConstInteger { Value = 4 })
            });
            var context = _Context(built);
            var result = built.Manager.RunEffectBatch(new EffectQueueItem[]
            {
                new EffectCommandQueueItem(context, new AddPlayerBuffEffectCommand(built.Ally, buff)),
                new EffectCommandQueueItem(context, new GainEnergyEffectCommand(built.Ally, 7)),
                new EffectCommandQueueItem(context, new RemovePlayerBuffEffectCommand(built.Ally, buff))
            });
            var gain = result.Events.OfType<GainEnergyEvent>().Single();
            Assert.That(gain.Info, Is.EqualTo(new EnergyInfo(7, 7)));
            Assert.That(built.Ally.EnergyManager.ToInfo(), Is.EqualTo(new EnergyInfo(3, 3)));
            var snapshots = result.Events.OfType<GeneralUpdateEvent>()
                .Where(evt => evt.Resources.HasValue)
                .Select(evt => evt.Resources.ValueOr(default(PlayerResourceInfo)).Energy).ToArray();
            Assert.That(snapshots, Is.EqualTo(new[] { new EnergyInfo(0, 7), new EnergyInfo(3, 3) }));
        }

        [Test]
        public void ExpiredCapacity_StopsContributingAtLifetimeUpdate()
        {
            var built = new GameplayManagerTestBuilder().Build();
            var buff = _PlayerBuff("temporary", new[]
            {
                new MaxHealthPlayerBuffPropertyEntity(new ConstInteger { Value = 30 })
            }, new TurnLifeTimePlayerBuffEntity(1));
            built.Ally.BuffManager.AddBuff(buff);
            _Observe(built);
            built.Ally.MainCharacter.HealthManager.GetHeal(30, default);
            built.Manager.ObserveRootAction(new UpdateTimingAction(GameTiming.AfterTurnEnd, SystemSource.Instance)).ToArray();
            Assert.That(buff.IsExpired(), Is.True);
            Assert.That(built.Ally.MainCharacter.MaxHealth, Is.EqualTo(100));
            Assert.That(built.Ally.MainCharacter.CurrentHealth, Is.EqualTo(100));
        }

        [Test]
        public void MissingDynamicValue_KeepsPreviousMaximum_AndRemovalRestoresBase()
        {
            var built = new GameplayManagerTestBuilder().Build();
            var property = new MaxEnergyPlayerBuffPropertyEntity(new PlayerIntegerProperty
            {
                Player = new NonePlayer(),
                Property = PlayerIntegerProperty.PlayerIntegerValueType.CurrentEnergy
            });
            var buff = _PlayerBuff("missing", new[] { property });
            built.Ally.BuffManager.AddBuff(buff);
            _Observe(built);
            Assert.That(built.Ally.MaxEnergy, Is.EqualTo(3));
            Assert.That(GameFormula.MaxEnergy(_Context(built), built.Ally).HasValue, Is.False);
            built.Ally.BuffManager.RemoveBuff(buff);
            _Observe(built);
            Assert.That(built.Ally.MaxEnergy, Is.EqualTo(3));
        }

        [Test]
        public void BattleCompletion_ClampsHealthToPermanentMaximum()
        {
            var instance = new AllyInstance(Guid.NewGuid(), "ally", 0, 80, 100, 0, 3,
                new List<CardInstance>(), 5);
            var completion = new AllyBattleCompletion(instance.Identity, 130, 0,
                Array.Empty<CardInstanceChangeSet>());
            var result = instance.ApplyBattleCompletion(completion);
            Assert.That(result.CurrentHealth, Is.EqualTo(100));
            Assert.That(result.MaxHealth, Is.EqualTo(100));
            Assert.That(result.CurrentEnergy, Is.EqualTo(3));
            Assert.That(instance.CurrentHealth, Is.EqualTo(80));
        }

        private static PlayerBuffEntity _PlayerBuff(string id, IEnumerable<IPlayerBuffPropertyEntity> properties,
            IPlayerBuffLifeTimeEntity lifetime = null)
            => new PlayerBuffEntity(id, Guid.NewGuid(), 1, 99, Option.None<IPlayerEntity>(), properties,
                lifetime ?? new AlwaysLifeTimePlayerBuffEntity(), new Dictionary<string, IReactionSessionEntity>());

        private static CharacterBuffEntity _CharacterBuff(IEnumerable<ICharacterBuffPropertyEntity> properties)
            => new CharacterBuffEntity("character", Guid.NewGuid(), 1, Option.None<IPlayerEntity>(), properties,
                new AlwaysLifeTimeCharacterBuffEntity(), new Dictionary<string, IReactionSessionEntity>());

        private static IIntegerValue _PlayerLevel() => new PlayerBuffIntegerProperty
        {
            PlayerBuff = new TriggeredPlayerBuff(),
            Property = PlayerBuffIntegerProperty.PlayerBuffIntegerValueType.Level
        };

        private static TriggerContext _Context(BuiltGameplay built)
            => new TriggerContext(built.Manager, new PlayerTrigger(built.Ally),
                new UpdateTimingAction(GameTiming.None, SystemSource.Instance));

        private static GeneralUpdateEvent[] _Observe(BuiltGameplay built)
            => built.Manager.ObserveRootAction(_Context(built).Action).Cast<GeneralUpdateEvent>().ToArray();

        private static EffectResult _Run(BuiltGameplay built, IEffectCommand command)
            => built.Manager.RunEffectBatch(new[] { new EffectCommandQueueItem(_Context(built), command) });
    }
}
