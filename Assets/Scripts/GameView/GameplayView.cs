using System;
using MortalGame.Presentation.Abstractions;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Sirenix.OdinInspector;
using Unity.VisualScripting;
using UnityEngine;
using MortalGame.GameData;
using MortalGame.GameModel;
using Optional;
using TMPro;

namespace MortalGame.GameView
{

    public interface IGameplayView : IAllCardDetailPanelView, IInteractionButtonView
    {
        void Init(
            IGameViewModel gameInfoModel,
            IGameplayActionReciever reciever,
            IGameplayModel statusWatcher,
            LocalizeLibrary localizeLibrary,
            DispositionLibrary dispositionLibrary);
        void Render(IReadOnlyCollection<IGameEvent> events, IGameplayActionReciever reciever);
        void DisableAllHandCards();
        void DisableAllInteraction();
        void RestorePlayerInteraction(CardManagerInfo managerInfo, CardCollectionInfo handInfo);
        UniTask DisposeCharacterViews();

        IEnumerable<ISelectableView> SelectableViews { get; }
        ISelectableView BasicSelectableView { get; }
        IWarningPopupPanel WarningPopupPanel { get; }
    }

    public interface IInteractionButtonView
    {
        DeckCardView DeckCardView { get; }
        GraveyardCardView GraveyardCardView { get; }
        EnemySelectedCardView EnemySelectedCardView { get; }
    }
    public interface IAllCardDetailPanelView
    {
        AllCardDetailPanel DetailPanel { get; }
        SingleCardDetailPopupPanel SinglePopupPanel { get; }
        FocusCardDetailView FocusCardDetailView { get; }
        ICardSelectionPanel CardSelectionPanel { get; }
    }

    public class GameplayView : MonoBehaviour, IGameplayView
    {
        [Header("臨時兩關標示（正式地圖導入後移除）")]
        [SerializeField] private TextMeshProUGUI _temporaryStageLabel;
        [SerializeField] private string _temporaryStageLabelFormat;

        [BoxGroup("Canvas")]
        [SerializeField]
        private Canvas _handCardCanvas;
        [BoxGroup("Canvas")]
        [SerializeField]
        private Canvas _overlayCanvas;

        [BoxGroup("PlayGround")]
        [SerializeField]
        private PlaygroundView _playGround;

        [BoxGroup("PlayGround")]
        [SerializeField]
        private TopBarInfoView _topBarInfoView;

        [BoxGroup("AllyView")]
        [SerializeField]
        private AllyInfoView _allyInfoView;
        [BoxGroup("AllyView")]
        [SerializeField]
        private AllyCharacterView _allyCharacterView;

        [BoxGroup("EnemyView")]
        [SerializeField]
        private EnemyInfoView _enemyInfoView;
        [BoxGroup("EnemyView")]
        [SerializeField]
        private EnemyCharacterView _enemyCharacterView;
        [BoxGroup("EnemyView")]
        [SerializeField]
        private EnemySelectedCardView _enemySelectedCardView;

        [BoxGroup("HandView")]
        [SerializeField]
        private AllyHandCardView _allyHandCardView;
        [BoxGroup("HandView")]
        [SerializeField]
        private DeckCardView _deckCardView;
        [BoxGroup("HandView")]
        [SerializeField]
        private GraveyardCardView _graveyardCardView;
        [BoxGroup("HandView")]
        [SerializeField]
        private SubmitView _submitView;

        [BoxGroup("Popup")]
        [SerializeField]
        private AllCardDetailPanel _allCardDetailPanel;
        [BoxGroup("Popup")]
        [SerializeField]
        private SingleCardDetailPopupPanel _singleCardDetailPopupPanel;
        [BoxGroup("Popup")]
        [SerializeField]
        private FocusCardDetailView _focusCardDetailView;
        [BoxGroup("Popup")]
        [SerializeField]
        private SimpleTitleInfoHintView _simpleHintView;
        [BoxGroup("Popup")]
        [SerializeField]
        private CardSelectionPanel _cardSelectionPanel;
        [BoxGroup("Popup")]
        [SerializeField]
        private WarningPopupPanel _warningPopupPanel;

        public IWarningPopupPanel WarningPopupPanel => _warningPopupPanel;

        AllCardDetailPanel IAllCardDetailPanelView.DetailPanel => _allCardDetailPanel;
        SingleCardDetailPopupPanel IAllCardDetailPanelView.SinglePopupPanel => _singleCardDetailPopupPanel;
        ICardSelectionPanel IAllCardDetailPanelView.CardSelectionPanel => _cardSelectionPanel;
        FocusCardDetailView IAllCardDetailPanelView.FocusCardDetailView => _focusCardDetailView;
        DeckCardView IInteractionButtonView.DeckCardView => _deckCardView;
        GraveyardCardView IInteractionButtonView.GraveyardCardView => _graveyardCardView;
        EnemySelectedCardView IInteractionButtonView.EnemySelectedCardView => _enemySelectedCardView;

        private IGameViewModel _gameViewModel;
        private Option<ICharacterAnimationLifetime> _allyCharacterLifetime =
            Option.None<ICharacterAnimationLifetime>();
        private Option<ICharacterAnimationLifetime> _enemyCharacterLifetime =
            Option.None<ICharacterAnimationLifetime>();
        private readonly List<UniTask> _retiredCharacterWorkers = new();

        public IEnumerable<ISelectableView> SelectableViews
        {
            get
            {
                return _allyHandCardView.SelectableViews
                    .Concat(_enemySelectedCardView.SelectableViews)
                    .Append(_allyCharacterView)
                    .Append(_enemyCharacterView);
            }
        }
        public ISelectableView BasicSelectableView => _playGround;

        public void ShowTemporaryStageLabel(int stageNumber, int stageCount)
        {
            _temporaryStageLabel.gameObject.SetActive(stageNumber > 0);
            if (stageNumber > 0)
                _temporaryStageLabel.text = string.Format(_temporaryStageLabelFormat, stageNumber, stageCount);
        }

        public void Init(
            IGameViewModel gameInfoModel,
            IGameplayActionReciever reciever,
            IGameplayModel statusWatcher,
            LocalizeLibrary localizeLibrary,
            DispositionLibrary dispositionLibrary)
        {
            _gameViewModel = gameInfoModel;

            _allyInfoView.Init(_gameViewModel, _topBarInfoView, _simpleHintView, localizeLibrary, dispositionLibrary);
            _allyHandCardView.Init(statusWatcher, reciever, _gameViewModel, this, localizeLibrary);
            _allyCharacterView.Init(statusWatcher);

            _enemyInfoView.Init(statusWatcher, _gameViewModel, _simpleHintView, localizeLibrary);
            _enemySelectedCardView.Init(statusWatcher, reciever, _gameViewModel, localizeLibrary);
            _enemyCharacterView.Init(statusWatcher);

            _deckCardView.Init(_gameViewModel);
            _graveyardCardView.Init(_gameViewModel);
            _submitView.Init(reciever);

            _focusCardDetailView.Init(_gameViewModel, localizeLibrary);
            _singleCardDetailPopupPanel.Init(_gameViewModel, localizeLibrary);
            _simpleHintView.Init(localizeLibrary);
        }

        public void Render(IReadOnlyCollection<IGameEvent> events, IGameplayActionReciever reciever)
        {
            foreach (var gameEvent in events)
            {
                ViewDiagnosticLogger.LogRenderEvent(gameEvent.GetType());
                switch (gameEvent)
                {
                    case GeneralUpdateEvent updateEvent:
                        _UpdateGeneralInfo(updateEvent);
                        break;
                    case InitialDeckOrderedEvent initialDeckOrderedEvent:
                        _gameViewModel.UpdateCardManagerInfo(initialDeckOrderedEvent.Faction, initialDeckOrderedEvent.CardManagerInfo);
                        break;
                    case CardFormChangedEvent formChangedEvent:
                        _gameViewModel.UpdateCardInfo(formChangedEvent.CardInfo);
                        break;
                    case AllySummonEvent allySummonEvent:
                        _AllySummonEvent(allySummonEvent);
                        break;
                    case EnemySummonEvent enemySummonEvent:
                        _EnemySummonEvent(enemySummonEvent);
                        break;
                    case RoundStartEvent roundStartEvent:
                        _UpdateRoundAndPlayer(roundStartEvent);
                        break;
                    case RecycleGraveyardToDeckEvent recycleGraveyardEvent:
                        _RecycleGraveyardEvent(recycleGraveyardEvent);
                        break;
                    case RecycleGraveyardToHandCardEvent recycleGraveyardHandCardEvent:
                        _RecycleGraveyardHandCardEvent(recycleGraveyardHandCardEvent);
                        break;
                    case DiscardHandCardEvent recycleHandCardEvent:
                        _DiscardHandCardEvent(recycleHandCardEvent);
                        break;
                    case DrawCardEvent drawCardEvent:
                        _DrawCardView(drawCardEvent, reciever);
                        break;
                    case MoveCardEvent moveCardEvent:
                        _MoveCardView(moveCardEvent);
                        break;
                    case AddCardEvent addCardEvent:
                        _AddCardView(addCardEvent);
                        break;
                    case EnemySelectCardEvent enemySelectCardEvent:
                        _SelectCardView(enemySelectCardEvent);
                        break;
                    case EnemyUnselectedCardEvent enemyUnselectedCardEvent:
                        _UnselectCardView(enemyUnselectedCardEvent);
                        break;
                    case PlayerExecuteStartEvent playerExecuteStartEvent:
                        _PlayerExecuteStart(playerExecuteStartEvent);
                        break;
                    case UsedCardEvent usedCardEvent:
                        _UsedCardView(usedCardEvent);
                        break;
                    case PlayerExecuteEndEvent playerExecuteEndEvent:
                        _PlayerExecuteEnd(playerExecuteEndEvent);
                        break;
                    case LoseEnergyEvent loseEnergyEvent:
                        _ConsumeEnergyView(loseEnergyEvent);
                        break;
                    case GainEnergyEvent gainEnergyEvent:
                        _gainEnergyView(gainEnergyEvent);
                        break;
                    case IncreaseDispositionEvent increaseDispositionEvent:
                        _IncreaseDispositionView(increaseDispositionEvent);
                        break;
                    case DecreaseDispositionEvent decreaseDispositionEvent:
                        _DecreaseDispositionView(decreaseDispositionEvent);
                        break;
                    case HealthEvent healthEvent:
                        _updateHealthView(healthEvent);
                        break;
                    case AddPlayerBuffEvent addBuffEvent:
                        _AddBuffView(addBuffEvent);
                        break;
                    case RemovePlayerBuffEvent removeBuffEvent:
                        _RemoveBuffView(removeBuffEvent);
                        break;
                    case RemoveCharacterBuffEvent removeCharacterBuffEvent:
                        _gameViewModel.RemoveCharacterBuffInfo(removeCharacterBuffEvent.Buff.Identity);
                        break;
                    case ModifyPlayerBuffLevelEvent modifyBuffEvent:
                        _gameViewModel.UpdatePlayerBuffInfo(modifyBuffEvent.Buff);
                        break;
                }
            }
        }

        public void DisableAllHandCards()
        {
            _gameViewModel.DisableHandCardsAction();
            if (_allyHandCardView != null)
                _allyHandCardView.DisableAllHandCardsAction();
        }
        public void DisableAllInteraction()
        {
            DisableAllHandCards();
            if (_submitView != null)
                _submitView.SetInteractable(false);
            // TODO: disable other interaction
        }

        public void RestorePlayerInteraction(CardManagerInfo managerInfo, CardCollectionInfo handInfo)
        {
            _gameViewModel.UpdateCardManagerInfo(Faction.Ally, managerInfo);
            _gameViewModel.UpdateCardCollectionInfo(Faction.Ally, handInfo);
            _gameViewModel.EnableHandCardsAction();
            _allyHandCardView.EnableHandCardsUseCardAction(handInfo);
            _submitView.SetInteractable(true);
        }

        public async UniTask DisposeCharacterViews()
        {
            var completions = _retiredCharacterWorkers.ToList();
            _retiredCharacterWorkers.Clear();

            DisposeAndCollect(_allyCharacterLifetime);
            DisposeAndCollect(_enemyCharacterLifetime);
            _allyCharacterLifetime = Option.None<ICharacterAnimationLifetime>();
            _enemyCharacterLifetime = Option.None<ICharacterAnimationLifetime>();

            await UniTask.WhenAll(
                completions.Select(task => task.SuppressCancellationThrow()));

            void DisposeAndCollect(Option<ICharacterAnimationLifetime> lifetimeOpt)
            {
                lifetimeOpt.MatchSome(lifetime =>
                {
                    lifetime.Dispose();
                    completions.Add(lifetime.Completion);
                });
            }
        }

        private void _UpdateGeneralInfo(GeneralUpdateEvent updateEvent)
        {
            updateEvent.Resources.MatchSome(resources =>
            {
                var health = resources.Characters.First(character => character.CharacterIdentity == resources.MainCharacterIdentity);
                switch (resources.Faction)
                {
                    case Faction.Ally:
                        _allyInfoView.UpdateResources(resources.Energy, health);
                        break;
                    case Faction.Enemy:
                        _enemyInfoView.UpdateResources(resources.Energy, health);
                        break;
                }
            });
            foreach (var playerBuffInfo in updateEvent.PlayerBuffInfos)
            {
                _gameViewModel.UpdatePlayerBuffInfo(playerBuffInfo);
            }
            foreach (var characterBuffInfo in updateEvent.CharacterBuffInfos)
            {
                _gameViewModel.UpdateCharacterBuffInfo(characterBuffInfo);
            }
            foreach (var cardInfo in updateEvent.CardInfos)
            {
                _gameViewModel.UpdateCardInfo(cardInfo);
            }
        }

        private void _AllySummonEvent(AllySummonEvent allySummonEvent)
        {
            _Retire(_allyCharacterLifetime);
            _allyCharacterLifetime = _allyCharacterView.SummonAlly(allySummonEvent).Some();
        }
        private void _EnemySummonEvent(EnemySummonEvent enemySummonEvent)
        {
            _Retire(_enemyCharacterLifetime);
            _enemyCharacterLifetime = _enemyCharacterView.SummonEnemy(enemySummonEvent).Some();
        }

        private void _Retire(Option<ICharacterAnimationLifetime> lifetimeOpt)
        {
            lifetimeOpt.MatchSome(lifetime =>
            {
                lifetime.Dispose();
                _retiredCharacterWorkers.Add(lifetime.Completion);
            });
        }
        private void _UpdateRoundAndPlayer(RoundStartEvent roundStartEvent)
        {
            _gameViewModel.UpdateDispositionInfo(
                new(roundStartEvent.Player.DispositionManager.CurrentDisposition,
                    roundStartEvent.Player.DispositionManager.MaxDisposition));
            _allyInfoView.SetPlayerInfo(roundStartEvent.Round, roundStartEvent.Player);
            _enemyInfoView.SetPlayerInfo(roundStartEvent.Enemy);
        }

        private void _DrawCardView(DrawCardEvent drawCardEvent, IGameplayActionReciever reciever)
        {
            _gameViewModel.UpdateCardInfo(drawCardEvent.NewCardInfo);
            _gameViewModel.UpdateCardManagerInfo(drawCardEvent.Faction, drawCardEvent.CardManagerInfo);

            switch (drawCardEvent.Faction)
            {
                case Faction.Ally:
                    _allyHandCardView.CreateCardView(
                        drawCardEvent.NewCardInfo);
                    break;
            }
        }

        private void _MoveCardView(MoveCardEvent moveCardEvent)
        {
            _gameViewModel.UpdateCardManagerInfo(moveCardEvent.Faction, moveCardEvent.CardManagerInfo);
            switch (moveCardEvent.Faction)
            {
                case Faction.Ally:
                    switch (moveCardEvent.Start)
                    {
                        case CardCollectionType.HandCard:
                            _allyHandCardView.RemoveCardView(moveCardEvent);
                            break;
                    }
                    break;
                case Faction.Enemy:
                    switch (moveCardEvent.Start)
                    {
                        case CardCollectionType.HandCard:
                            _enemySelectedCardView.RemoveCardView(moveCardEvent);
                            break;
                    }
                    break;
            }
        }

        private void _AddCardView(AddCardEvent addCardEvent)
        {
            _gameViewModel.UpdateCardInfo(addCardEvent.CardInfo);
            _gameViewModel.UpdateCardManagerInfo(addCardEvent.Faction, addCardEvent.CardManagerInfo);
            switch (addCardEvent.Faction)
            {
                case Faction.Ally:
                    switch (addCardEvent.Destination)
                    {
                        case CardCollectionType.HandCard:
                            _allyHandCardView.CreateCardView(addCardEvent.CardInfo);
                            break;
                    }
                    break;
            }
        }

        private void _RecycleGraveyardEvent(RecycleGraveyardToDeckEvent recycleGraveyardEvent)
        {
            _gameViewModel.UpdateCardManagerInfo(recycleGraveyardEvent.Faction, recycleGraveyardEvent.CardManagerInfo);
        }
        private void _RecycleGraveyardHandCardEvent(RecycleGraveyardToHandCardEvent recycleGraveyardHandCardEvent)
        {
            _gameViewModel.UpdateCardManagerInfo(recycleGraveyardHandCardEvent.Faction, recycleGraveyardHandCardEvent.CardManagerInfo);
            switch (recycleGraveyardHandCardEvent.Faction)
            {
                case Faction.Ally:
                    _allyHandCardView.CreateCardView(
                        recycleGraveyardHandCardEvent.RecycledCardInfo);
                    break;
            }
        }
        private void _DiscardHandCardEvent(DiscardHandCardEvent discardHandCardEvent)
        {
            _gameViewModel.UpdateCardManagerInfo(discardHandCardEvent.Faction, discardHandCardEvent.CardManagerInfo);
            switch (discardHandCardEvent.Faction)
            {
                case Faction.Ally:
                    _allyHandCardView.RecycleHandCards(discardHandCardEvent);
                    break;
                case Faction.Enemy:
                    _enemySelectedCardView.RemoveCardView(discardHandCardEvent);
                    break;
            }
        }

        private void _SelectCardView(EnemySelectCardEvent enemySelectCardEvent)
        {
            _gameViewModel.UpdateCardInfo(enemySelectCardEvent.SelectedCardInfo);
            _enemySelectedCardView.CreateCardView(enemySelectCardEvent);
        }
        private void _UnselectCardView(EnemyUnselectedCardEvent enemyUnselectedCardEvent)
        {
            _enemySelectedCardView.RemoveCardView(enemyUnselectedCardEvent);
        }

        private void _PlayerExecuteStart(PlayerExecuteStartEvent playerExecuteStartEvent)
        {
            _gameViewModel.UpdateCardManagerInfo(playerExecuteStartEvent.Faction, playerExecuteStartEvent.CardManagerInfo);
            _gameViewModel.UpdateCardCollectionInfo(playerExecuteStartEvent.Faction, playerExecuteStartEvent.HandCardInfo);
            if (playerExecuteStartEvent.Faction == Faction.Ally)
            {
                _gameViewModel.EnableHandCardsAction();
                _allyHandCardView.EnableHandCardsUseCardAction(playerExecuteStartEvent.HandCardInfo);
                _submitView.SetInteractable(true);
            }
        }
        private void _PlayerExecuteEnd(PlayerExecuteEndEvent playerExecuteEndEvent)
        {
            DisableAllInteraction();
            _gameViewModel.UpdateCardManagerInfo(playerExecuteEndEvent.Faction, playerExecuteEndEvent.CardManagerInfo);
        }
        private void _UsedCardView(UsedCardEvent usedCardEvent)
        {
            _gameViewModel.UpdateCardManagerInfo(usedCardEvent.Faction, usedCardEvent.CardManagerInfo);
            switch (usedCardEvent.Faction)
            {
                case Faction.Ally:
                    _allyHandCardView.RemoveCardView(usedCardEvent);
                    break;
                case Faction.Enemy:
                    _enemySelectedCardView.RemoveCardView(usedCardEvent);
                    break;
            }
        }

        private void _ConsumeEnergyView(LoseEnergyEvent loseEnergyEvent)
        {
            switch (loseEnergyEvent.Faction)
            {
                case Faction.Ally:
                    _allyInfoView.UpdateEnergy(loseEnergyEvent);
                    break;
                case Faction.Enemy:
                    _enemyInfoView.UpdateEnergy(loseEnergyEvent);
                    break;
            }
        }
        private void _gainEnergyView(GainEnergyEvent gainEnergyEvent)
        {
            switch (gainEnergyEvent.Faction)
            {
                case Faction.Ally:
                    _allyInfoView.UpdateEnergy(gainEnergyEvent);
                    break;
                case Faction.Enemy:
                    _enemyInfoView.UpdateEnergy(gainEnergyEvent);
                    break;
            }
        }
        private void _IncreaseDispositionView(IncreaseDispositionEvent increaseDispositionEvent)
        {
            _gameViewModel.UpdateDispositionInfo(increaseDispositionEvent.Info);
            _allyCharacterView.UpdateDisposition(increaseDispositionEvent);
        }
        private void _DecreaseDispositionView(DecreaseDispositionEvent decreaseDispositionEvent)
        {
            _gameViewModel.UpdateDispositionInfo(decreaseDispositionEvent.Info);
            _allyCharacterView.UpdateDisposition(decreaseDispositionEvent);
        }

        private void _updateHealthView(HealthEvent healthEvent)
        {
            switch (healthEvent.Faction)
            {
                case Faction.Ally:
                    _allyInfoView.UpdateHealth(healthEvent);
                    _allyCharacterView.UpdateHealth(healthEvent);
                    break;
                case Faction.Enemy:
                    _enemyInfoView.UpdateHealth(healthEvent);
                    _enemyCharacterView.UpdateHealth(healthEvent);
                    break;
            }
        }

        private void _AddBuffView(AddPlayerBuffEvent addBuffEvent)
        {
            switch (addBuffEvent.Faction)
            {
                case Faction.Ally:
                    _gameViewModel.UpdatePlayerBuffInfo(addBuffEvent.Buff);
                    _allyInfoView.AddBuff(addBuffEvent);
                    break;
                case Faction.Enemy:
                    _gameViewModel.UpdatePlayerBuffInfo(addBuffEvent.Buff);
                    _enemyInfoView.AddBuff(addBuffEvent);
                    break;
            }
        }
        private void _RemoveBuffView(RemovePlayerBuffEvent removeBuffEvent)
        {
            switch (removeBuffEvent.Faction)
            {
                case Faction.Ally:
                    _allyInfoView.RemoveBuff(removeBuffEvent);
                    break;
                case Faction.Enemy:
                    _enemyInfoView.RemoveBuff(removeBuffEvent);
                    break;
            }
            _gameViewModel.RemovePlayerBuffInfo(removeBuffEvent.Buff.Identity);
        }
    }
}
