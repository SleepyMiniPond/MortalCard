using System;
using MortalGame.GameData;
using System.Collections.Generic;
using System.Linq;
using Optional;
namespace MortalGame.GameModel
{
    public interface IPlayerEntity
    {
        Guid Identity { get; }
        Faction Faction { get; }
        IReadOnlyCollection<ICharacterEntity> Characters { get; }
        IPlayerCardManager CardManager { get; }
        int CurrentEnergy { get; }
        int MaxEnergy { get; }
        bool IsDead { get; }

        IEnergyManager EnergyManager { get; }
        IPlayerBuffManager BuffManager { get; }
        ICharacterEntity MainCharacter { get; }

        Option<CardPlayScope> TryBeginCardPlay(ICardEntity card);
        IReadOnlyList<IGameEvent> Update(TriggerContext triggerContext);
    }

    public interface IPlayerDispositionEntity : IPlayerEntity
    {
        IDispositionManager DispositionManager { get; }
    }

    public abstract class PlayerEntity : IPlayerEntity
    {
        private readonly Guid _identity;
        private readonly Faction _faction;
        private readonly IEnergyManager _energyManager;
        private readonly IPlayerBuffManager _buffManager;
        protected Option<Guid> _originPlayerInstanceGuid;
        protected IPlayerCardManager _cardManager;
        protected IReadOnlyCollection<CharacterEntity> _characters;

        public Guid Identity => _identity;
        public Faction Faction => _faction;
        public IEnergyManager EnergyManager => _energyManager;
        public IPlayerBuffManager BuffManager => _buffManager;
        public int CurrentEnergy => EnergyManager.Energy;
        public int MaxEnergy => EnergyManager.MaxEnergy;
        public Option<Guid> OriginPlayerInstanceGuid => _originPlayerInstanceGuid;
        public IReadOnlyCollection<ICharacterEntity> Characters => _characters;
        public IPlayerCardManager CardManager => _cardManager;

        public bool IsDead => MainCharacter.IsDead;

        // TODO: Implement main character with skills/assistant character
        public ICharacterEntity MainCharacter => Characters.First();

        public bool IsDummy => this == DummyPlayer.Instance;

        public PlayerEntity(
            Faction faction,
            int currentEnergy,
            int maxEnergy
        )
        {
            _identity = Guid.NewGuid();
            _faction = faction;
            _energyManager = new EnergyManager(currentEnergy, maxEnergy);
            _buffManager = new PlayerBuffManager();
        }

        // 牌區移動由 CardManager 執行；玩家可同步維護開始出牌時的自身狀態。
        public virtual Option<CardPlayScope> TryBeginCardPlay(ICardEntity card)
            => CardManager.TryPlayCard(card);

        public IReadOnlyList<IGameEvent> Update(TriggerContext triggerContext)
        {
            var playerBuffUpdate = _buffManager.Update(triggerContext, this);
            var characterBuffUpdates = _characters
                .Select(character => (Character: character, Result: character.BuffManager.Update(triggerContext, character)))
                .ToArray();
            var updatedPlayerBuffInfos = playerBuffUpdate.Updated
                .Select(buff => buff.ToInfo(triggerContext.Model)).ToList();

            var updatedCharacterBuffInfos = characterBuffUpdates
                .SelectMany(entry => entry.Result.Updated)
                .Select(buff => buff.ToInfo(triggerContext.Model)).ToList();

            // 壽命與 Session 更新後先求出本方全部上限，再一次套用，避免角色間讀到半套新狀態。
            // 動態 Value 每次觀察 Action 求值一次；缺值時保留該資源原本的有效上限。
            var maxEnergy = GameFormula.MaxEnergy(triggerContext, this);
            var maxHealth = _characters
                .Select(character => (Character: character, Maximum: GameFormula.MaxHealth(triggerContext, this, character)))
                .ToArray();
            var resourcesChanged = false;
            maxEnergy.MatchSome(maximum => resourcesChanged |= _energyManager.SetMaxEnergy(maximum));
            foreach (var entry in maxHealth)
                entry.Maximum.MatchSome(maximum => resourcesChanged |= entry.Character.HealthManager.SetMaxHp(maximum));

            var resources = resourcesChanged
                ? new PlayerResourceInfo(Faction, EnergyManager.ToInfo(), MainCharacter.Identity,
                    _characters.Select(character => new CharacterHealthInfo(character.Identity,
                        character.CurrentHealth, character.CurrentShield, character.MaxHealth)).ToArray()).Some()
                : Option.None<PlayerResourceInfo>();

            var updatedCards = _cardManager.Update(triggerContext).ToList();
            // 玩家 Buff 變動也會影響卡牌威力與費用，必須同步仍在反應牌區中的卡牌。
            if (playerBuffUpdate.HasChanges)
                updatedCards.AddRange(_cardManager.ReactionCards());

            var events = new List<IGameEvent>();
            events.AddRange(playerBuffUpdate.Removed.Select(buff =>
                new RemovePlayerBuffEvent(Faction, buff.ToInfo(triggerContext.Model))));
            events.AddRange(characterBuffUpdates.SelectMany(entry => entry.Result.Removed.Select(buff =>
                new RemoveCharacterBuffEvent(Faction, entry.Character.Identity, buff.ToInfo(triggerContext.Model)))));
            events.Add(new GeneralUpdateEvent(
                updatedPlayerBuffInfos,
                updatedCharacterBuffInfos,
                updatedCards.Distinct().Select(card => card.ToInfo(triggerContext.Model)).ToList(),
                resources));
            return events.ToArray();
        }
    }

    public class AllyEntity : PlayerEntity, IPlayerDispositionEntity
    {
        public IDispositionManager DispositionManager { get; }

        public AllyEntity(
            Guid originPlayerInstanceGuid,
            CharacterParameter[] characterParams,
            int currentEnergy,
            int maxEnergy,
            int handCardMaxCount,
            int currentDisposition,
            int maxDisposition,
            IGameContextManager gameContext) :
            base(
                Faction.Ally,
                currentEnergy,
                maxEnergy
            )
        {
            _originPlayerInstanceGuid = originPlayerInstanceGuid.Some();
            _characters = characterParams
                .Select(param => CharacterEntity.Create(param))
                .ToList();
            _cardManager = new PlayerCardManager(handCardMaxCount, gameContext.GameRandom);
            DispositionManager = new DispositionManager(currentDisposition, maxDisposition);
        }
    }

    public class EnemyEntity : PlayerEntity
    {
        public ISelectedCardEntity SelectedCards;
        public int EnergyRecoverPoint;
        public int TurnStartDrawCardCount;

        public EnemyEntity(
            CharacterParameter[] characterParams,
            int currentEnergy,
            int maxEnergy,
            int handCardMaxCount,
            int selectedCardMaxCount,
            int turnStartDrawCardCount,
            int energyRecoverPoint,
            IGameContextManager gameContext) :
            base(
                Faction.Enemy,
                currentEnergy,
                maxEnergy
            )
        {
            _originPlayerInstanceGuid = Option.None<Guid>();
            _characters = characterParams
                .Select(param => CharacterEntity.Create(param))
                .ToList();
            _cardManager = new PlayerCardManager(handCardMaxCount, gameContext.GameRandom);
            SelectedCards = new SelectedCardEntity(selectedCardMaxCount, new List<ICardEntity>());
            TurnStartDrawCardCount = turnStartDrawCardCount;
            EnergyRecoverPoint = energyRecoverPoint;
        }

        public bool TryGetRecommandSelectCard(IGameplayModel gameplayWatcher, out ICardEntity cardEntity)
        {
            if (UseCardLogic.TryGetRecommandSelectCard(gameplayWatcher, this, out cardEntity))
            {
                return SelectedCards.TryAddCard(cardEntity);
            }

            cardEntity = null;
            return false;
        }

        public override Option<CardPlayScope> TryBeginCardPlay(ICardEntity card)
        {
            var result = base.TryBeginCardPlay(card);
            if (result.HasValue)
                SelectedCards.RemoveCard(card);
            return result;
        }

        public bool TryGetNextUseCardAction(IGameplayModel gameplayWatcher,
            IReadOnlyCollection<Guid> attemptedCardIdentities, out UseCardAction useCardAction,
            out CardSelectionSession selectionSession)
            => UseCardLogic.TryGetNextUseCardAction(gameplayWatcher, this, attemptedCardIdentities, out useCardAction, out selectionSession);
    }

    public class DummyPlayer : PlayerEntity
    {
        public DummyPlayer() : base(Faction.None, 0, 0) { }

        public static DummyPlayer Instance = new DummyPlayer();
    }

    public static class PlayerEntityExtensions
    {
        public static Option<int> GetPlayerBuffAdditionProperty(
            this IPlayerEntity player, TriggerContext triggerContext, PlayerBuffProperty targetProperty)
        {
            var value = 0.Some();
            foreach (var playerBuff in player.BuffManager.Buffs)
            {
                var triggerBuff = new PlayerBuffTrigger(player, playerBuff);
                var playerBuffTriggerContext = triggerContext with { Triggered = triggerBuff };
                foreach (var property in playerBuff.Properties)
                {
                    if (property is IPlayerBuffIntegerPropertyEntity integerEntity &&
                        property.Property == targetProperty)
                    {
                        value = value
                            .Combine(integerEntity.Eval(playerBuffTriggerContext))
                            .FlatMap(values => GameplayIntegerMath.Add(values.Item1, values.Item2));
                    }
                }
            }
            return value;
        }
        public static float GetPlayerBuffRatioProperty(
            this IPlayerEntity player, TriggerContext triggerContext, PlayerBuffProperty targetProperty)
        {
            float ratio = 0f;
            foreach (var playerBuff in player.BuffManager.Buffs)
            {
                var triggerBuff = new PlayerBuffTrigger(player, playerBuff);
                var playerBuffTriggerContext = triggerContext with { Triggered = triggerBuff };
                foreach (var property in playerBuff.Properties)
                {
                    if (property is IPlayerBuffRatioPropertyEntity ratioEntity &&
                        property.Property == targetProperty)
                    {
                        ratio += ratioEntity.Eval(playerBuffTriggerContext);
                    }
                }
            }
            return ratio;
        }
        public static Option<IPlayerEntity> GetPlayer(this GameStatus status, Guid playerIdentity)
        {
            return status.Ally.Identity == playerIdentity ?
                (status.Ally as IPlayerEntity).Some() :
                status.Enemy.Identity == playerIdentity ?
                    (status.Enemy as IPlayerEntity).Some() :
                    Option.None<IPlayerEntity>();
        }
    }

}
