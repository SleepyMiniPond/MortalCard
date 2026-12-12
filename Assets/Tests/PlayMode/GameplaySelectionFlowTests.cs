using System;
using MortalGame.Exceptions;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using Cysharp.Threading.Tasks;
using MortalGame.GameData;
using MortalGame.GameModel;
using MortalGame.GameView;
using MortalGame.Presentation.Abstractions;
using MortalGame.Presenter;
using NUnit.Framework;
using Optional;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UniRx;

namespace MortalGame.Tests
{
    public sealed class GameplaySelectionFlowTests
    {
#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator CardSelectionPanel_EmitsIdentityForClickAndLongPress()
        {
            var setup = _Create();
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(
                "Assets/Prefab/UI/OverlayCanvas/CardSelectionPanel.prefab");
            var instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var panel = instance.GetComponent<CardSelectionPanel>();
                panel.Init(new GameViewModel(), ((IGameplayModel)setup.Model).ContextManager.LocalizeLibrary);
                var card = setup.Card.ToInfo(setup.Model);
                using var state = new ReactiveProperty<CardSelectionDisplayState>(new(
                    Array.AsReadOnly(new[] { card }), true, false, Array.Empty<Guid>(),
                    new CardSelectionPromptInfo(card.CardDataID, "first", 0, 1, 0, 1,
                        CardSelectionCountRule.RequiredExact)));
                var clicks = new List<Guid>();
                var longPresses = new List<Guid>();
                using var session = panel.Open(state);
                using var clickSubscription = session.CardClicked.Subscribe(clicks.Add);
                using var longPressSubscription = session.CardLongPressed.Subscribe(longPresses.Add);
                var view = instance.GetComponentInChildren<CardView>();
                var button = (Button)new UnityEditor.SerializedObject(view).FindProperty("_button").objectReferenceValue;
                var pointer = new UnityEngine.EventSystems.PointerEventData(null);

                UnityEngine.EventSystems.ExecuteEvents.Execute(button.gameObject, pointer,
                    UnityEngine.EventSystems.ExecuteEvents.pointerDownHandler);
                UnityEngine.EventSystems.ExecuteEvents.Execute(button.gameObject, pointer,
                    UnityEngine.EventSystems.ExecuteEvents.pointerUpHandler);
                Assert.That(clicks, Is.EqualTo(new[] { card.Identity }));

                UnityEngine.EventSystems.ExecuteEvents.Execute(button.gameObject, pointer,
                    UnityEngine.EventSystems.ExecuteEvents.pointerDownHandler);
                yield return new UnityEngine.WaitForSeconds(1.1f);
                UnityEngine.EventSystems.ExecuteEvents.Execute(button.gameObject, pointer,
                    UnityEngine.EventSystems.ExecuteEvents.pointerUpHandler);
                Assert.That(longPresses, Is.EqualTo(new[] { card.Identity }));
                Assert.That(clicks.Count, Is.EqualTo(1), "長按結束不得再發出點擊");
                session.Dispose();
            }
            finally
            {
                UnityEngine.Object.Destroy(instance);
            }
        }
#endif

        [UnityTest]
        public IEnumerator SelectionShortage_ShowsWarningAndRestoresWithoutSubmitting() => UniTask.ToCoroutine(async () =>
        {
            var s = _Create();
            using var cancellation = new CancellationTokenSource();
            var run = _RunLoop(s.Presenter, cancellation.Token);
            try
            {
                s.Presenter.RecieveEvent(new UseCardCommand(s.Card.Identity, Option.None<ISelectionTarget>()));
                await _Wait(() => s.Selection.RunCount == 1);
                s.Selection.Result.TrySetResult(new CardSelectionPresentationResult.Rejected(
                    new CardSelectionFailure(CardSelectionFailureReason.InsufficientCandidates, "first".Some())));
                await _Wait(() => s.View.RestoreCount == 1);
                Assert.That(s.Warning.RunCount, Is.EqualTo(1));
                Assert.That(s.Warning.Message, Is.EqualTo("候選不足"));
                Assert.That(s.Model.PopAllEvents(), Is.Empty);
                Assert.That(_Pending(s.Presenter).Count, Is.Zero);
            }
            finally
            {
                cancellation.Cancel();
                await _Cancel(run);
            }
        });

        private record OpenDetailEvent : IUniTaskPresenter.Event;
        private record CloseEvent : IUniTaskPresenter.Event;
        private sealed class PresenterLifetime : IDisposable
        {
            public bool Disposed;
            public void Dispose() => Disposed = true;
        }

        [UnityTest, Timeout(5000)]
        public IEnumerator PanelPresenter_WaitsForDetailThenAcceptsClose() => UniTask.ToCoroutine(async () =>
        {
            var presenter = new UniTaskPresenter();
            var lifetime = new PresenterLifetime();
            var detailClosed = new UniTaskCompletionSource();
            var handled = 0;
            var run = presenter.Run(lifetime, () => true, CancellationToken.None, Handle);
            presenter.TryEnqueueNextEvent(new OpenDetailEvent());
            await UniTask.NextFrame();
            presenter.TryEnqueueNextEvent(new CloseEvent());
            Assert.That(handled, Is.EqualTo(1));
            detailClosed.TrySetResult();
            await UniTask.NextFrame();
            presenter.TryEnqueueNextEvent(new CloseEvent());
            await run;
            Assert.That(handled, Is.EqualTo(2));
            Assert.That(lifetime.Disposed, Is.True);

            async UniTask<IUniTaskPresenter.Event> Handle(IUniTaskPresenter.Event evt)
            {
                handled++;
                if (evt is CloseEvent) return new IUniTaskPresenter.Halt();
                presenter.TryEnqueueNextEvent(new CloseEvent());
                await detailClosed.Task;
                return new IUniTaskPresenter.None();
            }
        });

        [UnityTest]
        public IEnumerator Run_DisablesInteractionBeforeStartingWorkers() => UniTask.ToCoroutine(async () =>
        {
            var s = _Create();
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var uiSawDisabled = false;
            typeof(GameplayPresenter).GetField("_uiPresenter", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(s.Presenter, new UIWorker(() => uiSawDisabled = s.View.Disabled));
            Exception cancelled = null;
            try { await s.Presenter.Run(cts.Token); }
            catch (OperationCanceledException error) { cancelled = error; }
            Assert.That(cancelled, Is.Not.Null);
            Assert.That(uiSawDisabled, Is.True, "啟動工作前須關閉互動，等待開始事件啟用");
            Assert.That(s.View.Events, Is.Empty);
            Assert.That(s.View.Disabled, Is.True);
            Assert.That(s.Model.BattleResult.HasValue, Is.False);
        });

        [UnityTest]
        public IEnumerator BattleEnd_RejectsInputAndDoesNotRestoreFromCancellationOrDelayedEvents() => UniTask.ToCoroutine(async () =>
        {
            var s = _Create();
            using var cts = new CancellationTokenSource();
            var modelTask = s.Model._PlayerExecute(cts.Token);
            var presenterTask = _RunLoop(s.Presenter, cts.Token);
            try
            {
                s.Presenter.RecieveEvent(new UseCardCommand(s.Card.Identity, Option.None<ISelectionTarget>()));
                await _Wait(() => s.Selection.RunCount == 1);
                var ally = ((IGameplayModel)s.Model).GameStatus.Ally;
                var completion = new AllyBattleCompletion(ally.OriginPlayerInstanceGuid.ValueOr(Guid.Empty),
                    100, 0, Array.Empty<CardInstanceChangeSet>());
                typeof(GameplayManager).GetField("_battleResult", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(s.Model, Option.Some(new BattleResult(true, completion.Some())));
                _AddEvent(s, new PlayerExecuteStartEvent(Faction.Ally, default, default));
                _AddEvent(s, new CardPlayRejectedEvent(Faction.Ally, s.Card.Identity));
                await _Wait(() => s.View.Events.OfType<CardPlayRejectedEvent>().Any());
                Assert.That(s.View.Disabled, Is.True);
                Assert.That(s.Warning.RunCount, Is.Zero);
                s.Selection.Result.TrySetResult(new CardSelectionPresentationResult.Cancelled());
                await _Wait(() => _Pending(s.Presenter).Count == 0);
                Assert.That(s.View.RestoreCount, Is.Zero);
                s.Presenter.RecieveEvent(new TurnSubmitCommand(Faction.Ally));
                Assert.That(_Pending(s.Presenter).Count, Is.Zero);
                Assert.That(s.View.Disabled, Is.True);
            }
            finally { cts.Cancel(); await _Cancel(modelTask); await _Cancel(presenterTask); }
        });

        [UnityTest]
        public IEnumerator FourFlows_BattleCompletionWaitsForAllCleanup() => UniTask.ToCoroutine(async () =>
        {
            using var lifetime = new CancellationTokenSource();
            var battle = new UniTaskCompletionSource();
            var cleaned = 0;
            var tasks = new[]
            {
                _Supervise(() => battle.Task, lifetime, BattleFlowKind.Battle, true),
                _Supervise(WaitAndClean, lifetime, BattleFlowKind.PlayerCommands),
                _Supervise(WaitAndClean, lifetime, BattleFlowKind.EventRendering),
                _Supervise(WaitAndClean, lifetime, BattleFlowKind.UI)
            };
            battle.TrySetResult();
            var errors = await UniTask.WhenAll(tasks);
            Assert.That(errors.All(error => error == null), Is.True);
            Assert.That(cleaned, Is.EqualTo(3), "須等三條流程的非同步清理完成");

            async UniTask WaitAndClean()
            {
                try { await UniTask.WaitUntilCanceled(lifetime.Token); }
                finally { await UniTask.NextFrame(); cleaned++; }
            }
        });

        [UnityTest]
        public IEnumerator FourFlows_FailureWaitsForCleanupAndPreservesOriginalError() => UniTask.ToCoroutine(async () =>
        {
            using var lifetime = new CancellationTokenSource();
            var failure = new InvalidOperationException("測試 UI 失敗");
            var cleaned = 0;
            var errors = await UniTask.WhenAll(new[]
            {
                _Supervise(WaitAndClean, lifetime, BattleFlowKind.Battle, true),
                _Supervise(WaitAndClean, lifetime, BattleFlowKind.PlayerCommands),
                _Supervise(WaitAndClean, lifetime, BattleFlowKind.EventRendering),
                _Supervise(() => throw failure, lifetime, BattleFlowKind.UI)
            });
            Assert.That(errors.Single(error => error != null), Is.SameAs(failure));
            Assert.That(cleaned, Is.EqualTo(3));

            async UniTask WaitAndClean()
            {
                try { await UniTask.WaitUntilCanceled(lifetime.Token); }
                finally { await UniTask.NextFrame(); cleaned++; }
            }
        });

        [UnityTest]
        public IEnumerator UiCompletionBeforeBattle_IsReportedAsUnexpectedEnd() => UniTask.ToCoroutine(async () =>
        {
            using var lifetime = new CancellationTokenSource();
            var error = await _Supervise(() => UniTask.CompletedTask, lifetime, BattleFlowKind.UI);
            Assert.That(error, Is.TypeOf<UnexpectedBattleFlowCompletionException>());
            Assert.That(((UnexpectedBattleFlowCompletionException)error).FlowKind, Is.EqualTo(BattleFlowKind.UI));
            Assert.That(error.Message, Does.Contain("UI流程"));
            Assert.That(lifetime.IsCancellationRequested, Is.True);
        });

        [UnityTest]
        public IEnumerator SelectionWait_KeepsRenderingAndRejectsDuplicateInput() => UniTask.ToCoroutine(async () =>
        {
            var s = _Create();
            using var cts = new CancellationTokenSource();
            var modelTask = s.Model._PlayerExecute(cts.Token);
            var presenterTask = _RunLoop(s.Presenter, cts.Token);
            try
            {
                s.Presenter.RecieveEvent(new UseCardCommand(s.Card.Identity, Option.None<ISelectionTarget>()));
                await _Wait(() => s.Selection.RunCount == 1);
                var rendered = s.View.RenderCount;
                _AddEvent(s, new GeneralUpdateEvent(Array.Empty<CardInfo>(), Option.None<PlayerResourceInfo>()));
                _AddEvent(s, new PlayerExecuteStartEvent(Faction.Ally, default, default, Option.Some(Guid.NewGuid())));
                await _Wait(() => s.View.RenderCount > rendered);
                Assert.That(_Pending(s.Presenter).Count, Is.EqualTo(1));
                Assert.That(s.View.Disabled, Is.True, "回合開始事件不得清除選取中的指令");
                rendered = s.View.RenderCount;
                await UniTask.NextFrame();
                await UniTask.NextFrame();
                Assert.That(s.View.RenderCount, Is.EqualTo(rendered), "沒有事件時不須呼叫 Render");
                s.Presenter.RecieveEvent(new TurnSubmitCommand(Faction.Ally));
                s.Selection.Result.TrySetResult(new CardSelectionPresentationResult.Cancelled());
                await _Wait(() => s.View.RestoreCount == 1);
                Assert.That(s.View.Disabled, Is.False);
                Assert.That(s.View.Events.OfType<PlayerExecuteEndEvent>(), Is.Empty);
            }
            finally { cts.Cancel(); await _Cancel(modelTask); await _Cancel(presenterTask); }
        });

        [UnityTest]
        public IEnumerator ReusedCommand_DoesNotKeepWaitingForPreviousEntry() => UniTask.ToCoroutine(async () =>
        {
            var s = _Create();
            using var cts = new CancellationTokenSource();
            var modelTask = s.Model._PlayerExecute(cts.Token);
            var presenterTask = _RunLoop(s.Presenter, cts.Token);
            try
            {
                var command = new UseCardCommand(s.Card.Identity, Option.None<ISelectionTarget>());
                s.View.OnRestore = () =>
                {
                    s.View.OnRestore = null;
                    s.Presenter.RecieveEvent(command);
                };
                s.Presenter.RecieveEvent(command);
                await _Wait(() => s.Selection.RunCount == 1);
                s.Selection.Result.TrySetResult(new CardSelectionPresentationResult.Cancelled());
                await _Wait(() => s.Selection.RunCount == 2 && s.View.RestoreCount == 2);
                Assert.That(_Pending(s.Presenter).Count, Is.Zero);
                Assert.That(s.View.Disabled, Is.False);
            }
            finally { cts.Cancel(); await _Cancel(modelTask); await _Cancel(presenterTask); }
        });

        [UnityTest]
        public IEnumerator RenderFailure_CancelsAndWaitsForSelectionCleanup() => UniTask.ToCoroutine(async () =>
        {
            var s = _Create();
            using var cts = new CancellationTokenSource();
            var modelTask = s.Model._PlayerExecute(cts.Token);
            var presenterTask = _RunLoop(s.Presenter, cts.Token);
            try
            {
                s.Presenter.RecieveEvent(new UseCardCommand(s.Card.Identity, Option.None<ISelectionTarget>()));
                await _Wait(() => s.Selection.RunCount == 1);
                s.View.OnRender = () => throw new InvalidOperationException("測試畫面呈現失敗");
                _AddEvent(s, new GeneralUpdateEvent(Array.Empty<CardInfo>(), Option.None<PlayerResourceInfo>()));
                Exception failure = null;
                try { await presenterTask; } catch (InvalidOperationException error) { failure = error; }
                Assert.That(failure, Is.Not.Null);
                Assert.That(s.Selection.Exited, Is.True);
                Assert.That(s.View.RestoreCount, Is.Zero);
                Assert.That(s.View.Disabled, Is.True);
            }
            finally { cts.Cancel(); await _Cancel(modelTask); }
        });

        [UnityTest]
        public IEnumerator CancellationAfterSubmission_DoesNotRestoreWithoutReadyEvent() => UniTask.ToCoroutine(async () =>
        {
            var s = _Create();
            using var modelCts = new CancellationTokenSource();
            using var presenterCts = new CancellationTokenSource();
            var modelTask = s.Model._PlayerExecute(modelCts.Token);
            var presenterTask = _RunLoop(s.Presenter, presenterCts.Token);
            s.Presenter.RecieveEvent(new UseCardCommand(s.Card.Identity, Option.None<ISelectionTarget>()));
            await _Wait(() => s.Selection.RunCount == 1);
            modelCts.Cancel();
            await _Cancel(modelTask);
            s.Selection.Result.TrySetResult(new CardSelectionPresentationResult.Completed(s.Draft));
            await UniTask.NextFrame();
            Assert.That(_Pending(s.Presenter).Count, Is.EqualTo(1), "未收到完成事件前須保留指令");
            presenterCts.Cancel();
            await _Cancel(presenterTask);
            Assert.That(s.View.RestoreCount, Is.Zero);
            Assert.That(s.View.Disabled, Is.True);
        });

        [UnityTest]
        public IEnumerator Confirm_PlaysOnceAndAllowsNextCommand() => UniTask.ToCoroutine(async () =>
        {
            var s = _Create();
            using var cts = new CancellationTokenSource();
            var modelTask = s.Model._PlayerExecute(cts.Token);
            var presenterTask = _RunLoop(s.Presenter, cts.Token);
            try
            {
                s.Presenter.RecieveEvent(new UseCardCommand(s.Card.Identity, Option.None<ISelectionTarget>()));
                await _Wait(() => s.Selection.RunCount == 1);
                s.Presenter.RecieveEvent(new UseCardCommand(s.Card.Identity, Option.None<ISelectionTarget>()));
                s.Selection.Result.TrySetResult(new CardSelectionPresentationResult.Completed(s.Draft));
                await _Wait(() => s.View.Events.OfType<UsedCardEvent>().Any());
                Assert.That(s.View.Events.OfType<UsedCardEvent>().Count(), Is.EqualTo(1));
                Assert.That(s.Selection.RunCount, Is.EqualTo(1));
                Assert.That(s.Warning.RunCount, Is.Zero);
                Assert.That(s.View.RestoreCount, Is.Zero, "成功出牌由操作開始事件恢復互動");
                Assert.That(s.View.Disabled, Is.False);
                var starts = s.View.Events.OfType<PlayerExecuteStartEvent>().ToArray();
                Assert.That(starts[0].CompletedCardIdentity.HasValue, Is.False);
                Assert.That(starts[1].CompletedCardIdentity, Is.EqualTo(Option.Some(s.Card.Identity)));
                s.Presenter.RecieveEvent(new TurnSubmitCommand(Faction.Ally));
                await _Wait(() => s.View.Events.OfType<PlayerExecuteEndEvent>().Any());
                Assert.That(s.View.Disabled, Is.True);
                Assert.That(_Pending(s.Presenter).Count, Is.Zero);
            }
            finally { cts.Cancel(); await _Cancel(modelTask); await _Cancel(presenterTask); }
        });

        [UnityTest]
        public IEnumerator Cancel_RejectsDuplicateCommandsAndRestoresLatestHand() => UniTask.ToCoroutine(async () =>
        {
            var s = _Create();
            using var cts = new CancellationTokenSource();
            var modelTask = s.Model._PlayerExecute(cts.Token);
            var presenterTask = _RunLoop(s.Presenter, cts.Token);
            try
            {
                s.Presenter.RecieveEvent(new UseCardCommand(s.Card.Identity, Option.None<ISelectionTarget>()));
                s.Presenter.RecieveEvent(new TurnSubmitCommand(Faction.Ally));
                await _Wait(() => s.Selection.RunCount == 1);
                Assert.That(s.View.Disabled, Is.True);
                s.Selection.Result.TrySetResult(new CardSelectionPresentationResult.Cancelled());
                await _Wait(() => s.View.RestoreCount == 1);
                Assert.That(s.View.Disabled, Is.False);
                Assert.That(s.View.Events.OfType<PlayerExecuteEndEvent>(), Is.Empty);
                Assert.That(s.View.Hand.CardInfos.Keys.Select(card => card.Identity), Does.Contain(s.Card.Identity));
                Assert.That(s.View.Events.OfType<UsedCardEvent>(), Is.Empty);
                Assert.That(s.Warning.RunCount, Is.Zero);
            }
            finally { cts.Cancel(); await _Cancel(modelTask); await _Cancel(presenterTask); }
            Assert.That(s.View.Disabled, Is.True);
        });

        [UnityTest]
        public IEnumerator RejectionNotice_BlocksInputUntilReadyEventIsPresented() => UniTask.ToCoroutine(async () =>
        {
            var s = _Create();
            s.Warning.Closed = new UniTaskCompletionSource();
            using var cts = new CancellationTokenSource();
            var modelTask = s.Model._PlayerExecute(cts.Token);
            var presenterTask = _RunLoop(s.Presenter, cts.Token);
            try
            {
                s.Presenter.RecieveEvent(new UseCardCommand(s.Card.Identity, Option.None<ISelectionTarget>()));
                await _Wait(() => s.Selection.RunCount == 1);
                s.Selection.Result.TrySetResult(new CardSelectionPresentationResult.Completed(
                    s.Draft.WithSelection("unexpected-group", new ExistCardSubSelectionAction(Array.Empty<Guid>()))));
                await _Wait(() => s.Warning.RunCount == 1);
                Assert.That(s.View.Events.OfType<CardPlayRejectedEvent>().Count(), Is.EqualTo(1));
                Assert.That(s.View.Events.OfType<PlayerExecuteStartEvent>().Count(), Is.EqualTo(1));
                Assert.That(s.View.Disabled, Is.True);
                s.Presenter.RecieveEvent(new TurnSubmitCommand(Faction.Ally));
                s.Warning.Closed.TrySetResult();
                await _Wait(() => s.View.Events.OfType<PlayerExecuteStartEvent>().Count() == 2);
                Assert.That(s.View.Disabled, Is.False);
                Assert.That(s.View.RestoreCount, Is.Zero);
                Assert.That(_Pending(s.Presenter).Count, Is.Zero);
                Assert.That(s.View.Events.OfType<PlayerExecuteEndEvent>(), Is.Empty);
            }
            finally { cts.Cancel(); await _Cancel(modelTask); await _Cancel(presenterTask); }
        });

        [UnityTest]
        public IEnumerator SceneCancellationDuringRejection_DoesNotPresentReadyEvent() => UniTask.ToCoroutine(async () =>
        {
            var s = _Create();
            s.Warning.Closed = new UniTaskCompletionSource();
            using var cts = new CancellationTokenSource();
            var modelTask = s.Model._PlayerExecute(cts.Token);
            var presenterTask = _RunLoop(s.Presenter, cts.Token);
            s.Presenter.RecieveEvent(new UseCardCommand(s.Card.Identity, Option.None<ISelectionTarget>()));
            await _Wait(() => s.Selection.RunCount == 1);
            s.Selection.Result.TrySetResult(new CardSelectionPresentationResult.Completed(
                s.Draft.WithSelection("unexpected-group", new ExistCardSubSelectionAction(Array.Empty<Guid>()))));
            await _Wait(() => s.Warning.RunCount == 1);
            cts.Cancel();
            await _Cancel(modelTask);
            await _Cancel(presenterTask);
            Assert.That(s.View.Events.OfType<PlayerExecuteStartEvent>().Count(), Is.EqualTo(1));
            Assert.That(s.View.RestoreCount, Is.Zero);
            Assert.That(s.View.Disabled, Is.True);
        });

        [UnityTest]
        public IEnumerator ModelReject_ShowsFailureAfterRenderingAndRestoresInteraction() => UniTask.ToCoroutine(async () =>
        {
            var s = _Create();
            using var cts = new CancellationTokenSource();
            var modelTask = s.Model._PlayerExecute(cts.Token);
            var presenterTask = _RunLoop(s.Presenter, cts.Token);
            try
            {
                s.Presenter.RecieveEvent(new UseCardCommand(s.Card.Identity, Option.None<ISelectionTarget>()));
                await _Wait(() => s.Selection.RunCount == 1);
                s.Selection.Result.TrySetResult(new CardSelectionPresentationResult.Completed(
                    s.Draft.WithSelection("unexpected-group", new ExistCardSubSelectionAction(Array.Empty<Guid>()))));
                await _Wait(() => s.View.Events.OfType<PlayerExecuteStartEvent>().Count() == 2);
                Assert.That(s.Warning.RunCount, Is.EqualTo(1));
                Assert.That(s.View.Events.OfType<UsedCardEvent>(), Is.Empty);
                var rejected = s.View.Events.OfType<CardPlayRejectedEvent>().Single();
                Assert.That(rejected.CardIdentity, Is.EqualTo(s.Card.Identity));
                Assert.That(s.View.RestoreCount, Is.Zero);
                Assert.That(s.View.Disabled, Is.False);
                Assert.That(s.Model.GetCard(s.Card.Identity).HasValue, Is.True);
                Assert.That(_Pending(s.Presenter).Count, Is.Zero);
                Assert.That(s.View.Events.OfType<PlayerExecuteEndEvent>(), Is.Empty);
            }
            finally { cts.Cancel(); await _Cancel(modelTask); await _Cancel(presenterTask); }
        });

        [UnityTest]
        public IEnumerator SceneCancellation_DoesNotRestoreInteraction() => UniTask.ToCoroutine(async () =>
        {
            var s = _Create();
            using var cts = new CancellationTokenSource();
            var modelTask = s.Model._PlayerExecute(cts.Token);
            var presenterTask = _RunLoop(s.Presenter, cts.Token);
            s.Presenter.RecieveEvent(new UseCardCommand(s.Card.Identity, Option.None<ISelectionTarget>()));
            await _Wait(() => s.Selection.RunCount == 1);
            cts.Cancel();
            await _Cancel(modelTask);
            await _Cancel(presenterTask);
            Assert.That(s.View.RestoreCount, Is.Zero);
            Assert.That(s.View.Disabled, Is.True);
        });

        [UnityTest]
        public IEnumerator TurnSubmit_AllowsCommandsOnNextPlayerPhase() => UniTask.ToCoroutine(async () =>
        {
            var s = _Create();
            using var cts = new CancellationTokenSource();
            var firstPhase = s.Model._PlayerExecute(cts.Token);
            var presenterTask = _RunLoop(s.Presenter, cts.Token);
            UniTask secondPhase = UniTask.CompletedTask;
            try
            {
                s.Presenter.RecieveEvent(new TurnSubmitCommand(Faction.Ally));
                await firstPhase;
                secondPhase = s.Model._PlayerExecute(cts.Token);
                await _Wait(() => s.View.Events.OfType<PlayerExecuteStartEvent>().Count() == 2);
                var restoredBeforeSelection = s.View.RestoreCount;
                s.Presenter.RecieveEvent(new UseCardCommand(s.Card.Identity, Option.None<ISelectionTarget>()));
                await _Wait(() => s.Selection.RunCount == 1);
                s.Selection.Result.TrySetResult(new CardSelectionPresentationResult.Cancelled());
                await _Wait(() => s.View.RestoreCount == restoredBeforeSelection + 1);
            }
            finally { cts.Cancel(); await _Cancel(secondPhase); await _Cancel(presenterTask); }
        });

        [UnityTest]
        public IEnumerator CompositionFlow_UsesRealPresenterForBothRounds() => _RunComposition(false);

        [UnityTest]
        public IEnumerator CompositionFlow_CancellationClosesPanelAndExpiresOffers() => _RunComposition(true);

        private static IEnumerator _RunComposition(bool cancel) => UniTask.ToCoroutine(async () =>
        {
            var setup = _Create();
            IGameplayModel model = setup.Model;
            var data = model.ContextManager.CardLibrary.GetStandardCardData(setup.Card.CardDataId);
            data.Cost = 2;
            data.Power = 6;
            data.SubSelects.Add(new CardTemplateSelectionGroup
            {
                Id = "template", OfferCount = 3, TemplateCardDataIds = new() { data.ID }
            });
            data.SubSelects.Add(new CardEffectSelectionGroup
            {
                Id = "effect", TemplateSelectionId = "template", OfferCount = 3,
                PoolsByTemplateId = new() { [data.ID] = new() { new CardEffectOption { Id = "effect", DescriptionKey = "option" } } }
            });
            var panel = new CompositionPanel();
            using var cancellation = new CancellationTokenSource();
            using var session = CardSelectionSession.Begin(model, setup.Card.Identity, cancellation.Token);
            var flow = new CardSelectionFlow(new SubSelectionPresenter(new GameViewModel(),
                model.ContextManager.LocalizeLibrary, new CompositionDetail(), panel));
            var run = flow.RunSubSelection(model, setup.Draft, cancellation.Token);
            try
            {
                await _Wait(() => panel.OpenCount == 1);
                var offer = ((CardSelectionQueryResult.NextStep)CardSelectionQuery.PrepareNext(model, setup.Draft)).Info;
                if (cancel)
                {
                    cancellation.Cancel();
                    try { await run; Assert.Fail("預期取消"); }
                    catch (OperationCanceledException) { }
                    Assert.That(panel.CloseCount, Is.EqualTo(1));
                    var expired = setup.Draft.WithSelection("template", new CardTemplateSubSelectionAction(data.ID, offer.OfferIdentity));
                    Assert.That(CardSelectionQuery.QueryNext(model, expired), Is.TypeOf<CardSelectionQueryResult.Rejected>());
                    return;
                }
                var template = panel.State.Value.Candidates.Single();
                Assert.That(template.Cost.ValueOr(-1), Is.EqualTo(2));
                Assert.That(template.Power.ValueOr(-1), Is.EqualTo(6));
                panel.Click(template.Identity);
                await UniTask.NextFrame();
                panel.ConfirmButton.onClick.Invoke();
                await _Wait(() => panel.OpenCount == 2);
                var effect = panel.State.Value.Candidates.Single();
                Assert.That(effect.Cost.ValueOr(-1), Is.EqualTo(2));
                Assert.That(effect.Power.ValueOr(-1), Is.EqualTo(6));
                Assert.That(effect.DescriptionFragmentsOnly, Is.True);
                Assert.That(effect.DescriptionFragments.Single().Key, Is.EqualTo("option"));
                panel.Click(effect.Identity);
                await UniTask.NextFrame();
                panel.ConfirmButton.onClick.Invoke();
                var completed = (CardSelectionPresentationResult.Completed)await run;
                Assert.That(CardSelectionQuery.ValidateComplete(model, setup.Card,
                    model.GameStatus.Ally, completed.Draft.MainSelectionAction, completed.Draft.SelectedGroups),
                    Is.TypeOf<CardSelectionQueryResult.Completed>());
                Assert.That(panel.CloseCount, Is.EqualTo(2));
                Assert.That(model.ContextManager.Context, Is.SameAs(GameContext.EMPTY));
            }
            finally
            {
                cancellation.Cancel();
                panel.Dispose();
            }
        });

        private sealed class CompositionPanel : ICardSelectionPanel, IDisposable
        {
            private readonly UnityEngine.GameObject _root = new("合成選取測試");
            public Button[] CloseButtons { get; }
            public Button ConfirmButton { get; }
            public Button VisibleToggleButton { get; }
            public int OpenCount;
            public int CloseCount;
            public IReadOnlyReactiveProperty<CardSelectionDisplayState> State;
            private readonly Subject<Guid> _cardClicked = new();
            private readonly Subject<Guid> _cardLongPressed = new();
            public IObservable<Guid> CardClicked => _cardClicked;
            public IObservable<Guid> CardLongPressed => _cardLongPressed;
            public void Click(Guid identity) => _cardClicked.OnNext(identity);
            public CompositionPanel()
            {
                Button Create()
                {
                    var button = new UnityEngine.GameObject("按鈕", typeof(UnityEngine.RectTransform), typeof(Button));
                    button.transform.SetParent(_root.transform);
                    return button.GetComponent<Button>();
                }
                CloseButtons = new[] { Create() }; ConfirmButton = Create(); VisibleToggleButton = Create();
            }
            public void Init(IGameViewModel model, LocalizeLibrary localization) { }
            public ICardSelectionSession Open(IReadOnlyReactiveProperty<CardSelectionDisplayState> state)
            {
                OpenCount++;
                State = state;
                return new TestSession(this);
            }
            public void Close() => CloseCount++;
            public void Dispose()
            {
                _cardClicked.Dispose();
                _cardLongPressed.Dispose();
                UnityEngine.Object.DestroyImmediate(_root);
            }
            private sealed class TestSession : ICardSelectionSession
            {
                private readonly CompositionPanel _owner;
                private bool _isDisposed;
                public TestSession(CompositionPanel owner) => _owner = owner;
                public IObservable<Unit> CloseRequested => _owner.CloseButtons.Select(b => b.OnClickAsObservable()).Merge();
                public IObservable<Unit> ConfirmRequested => _owner.ConfirmButton.OnClickAsObservable();
                public IObservable<Unit> VisibilityToggleRequested => _owner.VisibleToggleButton.OnClickAsObservable();
                public IObservable<Guid> CardClicked => _owner.CardClicked;
                public IObservable<Guid> CardLongPressed => _owner.CardLongPressed;
                public void Dispose()
                {
                    if (_isDisposed) return;
                    _isDisposed = true;
                    _owner.Close();
                }
            }
        }

        private sealed class CompositionDetail : ISingleCardDetailPopupPanel
        {
            public void Init(IGameViewModel model, LocalizeLibrary localization) { }
            public ISingleCardDetailSession Open(IReadOnlyReactiveProperty<SingleCardDetailDisplayState> state) => new TestSession();
            private sealed class TestSession : ISingleCardDetailSession
            {
                public IObservable<Unit> CloseRequested => Observable.Return(Unit.Default);
                public void Dispose() { }
            }
        }

        private static Setup _Create()
        {
            var data = new StandardCardData { ID = "selection-flow", Cost = 0, Power = 0, Themes = Array.Empty<CardTheme>() };
            var library = new CardLibrary(new Dictionary<string, CardData> { [data.ID] = data });
            var context = new GameContextManager(library,
                new CardBuffLibrary(new Dictionary<string, CardBuffData>()),
                new PlayerBuffLibrary(new Dictionary<string, PlayerBuffData>()),
                new CharacterBuffLibrary(new Dictionary<string, CharacterBuffData>()),
                new DispositionLibrary(new[] { new DispositionData("test", 1, 0, 0) }),
                new LocalizeLibrary(new Dictionary<LocalizeTitleInfoType, IReadOnlyDictionary<string, LocalizeTitleInfoData>>(),
                    new Dictionary<LocalizeInfoType, IReadOnlyDictionary<string, LocalizeInfoData>>
                    {
                        [LocalizeInfoType.UI] = new Dictionary<string, LocalizeInfoData>
                        {
                            ["CardSelection_Rejected"] = new("請重新操作"),
                            ["CardSelection_InsufficientCandidates"] = new("候選不足")
                        }
                    }),
                new GameRandom(1), CardPropertyEntityFactory.CreateDefault(),
                CardBuffPropertyEntityFactory.CreateDefault(), CardBuffLifeTimeEntityFactory.CreateDefault(),
                ReactionSessionEntityFactory.CreateDefault(), PlayerBuffPropertyEntityFactory.CreateDefault(),
                PlayerBuffLifeTimeEntityFactory.CreateDefault(), CharacterBuffPropertyEntityFactory.CreateDefault(),
                CharacterBuffLifeTimeEntityFactory.CreateDefault());
            var characters = new[] { new CharacterParameter { NameKey = "test", CurrentHealth = 100, MaxHealth = 100 } };
            var ally = new AllyEntity(Guid.NewGuid(), characters, 0, 3, 5, 0, 10, context);
            var enemy = new EnemyEntity(characters, 0, 3, 5, 3, 0, 0, context);
            var status = new GameStatus();
            status.SummonAlly(ally); status.SummonEnemy(enemy);
            var manager = (GameplayManager)typeof(GameplayManager).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
                null, new[] { typeof(GameStageSetting), typeof(GameContextManager), typeof(GameStatus) }, null)
                .Invoke(new object[] { default(GameStageSetting), context, status });
            var card = CardEntity.RuntimeCreateFromId(data.ID, library, CardPropertyEntityFactory.CreateDefault());
            ally.CardManager.HandCard.AddCard(card);
            typeof(GameplayManager).GetField("_gameActions", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(manager, new UniTaskAwaitableQueue<IGameAction>());
            var view = new View();
            var selection = new Selection();
            var warning = new Warning();
            // 測試僅執行操作迴圈，所需替身在此注入，不為正式 Presenter 增加測試建構子。
            var presenter = (GameplayPresenter)FormatterServices.GetUninitializedObject(typeof(GameplayPresenter));
            SetField("_gameplayView", view);
            SetField("_gameplayManager", manager);
            SetField("_cardSelectionFlow", selection);
            SetField("_warningPopupPresenter", warning);
            var queueField = typeof(GameplayPresenter).GetField("_pendingGameCommands",
                BindingFlags.Instance | BindingFlags.NonPublic);
            queueField.SetValue(presenter, Activator.CreateInstance(queueField.FieldType));
            return new Setup(manager, card, CardSelectionDraft.Create(card, ally, MainSelectionAction.Empty),
                presenter, view, selection, warning);

            void SetField(string name, object value) => typeof(GameplayPresenter)
                .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(presenter, value);
        }
        private static async UniTask _RunLoop(GameplayPresenter presenter, CancellationToken token)
        {
            // 定向測試只啟動操作與呈現，使用正式生命週期監督方法。
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
            try
            {
                var errors = await UniTask.WhenAll(new[]
                {
                    _Supervise(() => Invoke("_ProcessCommands", lifetime.Token),
                        lifetime, BattleFlowKind.PlayerCommands),
                    _Supervise(() => Invoke("_RenderEvents", lifetime.Token),
                        lifetime, BattleFlowKind.EventRendering)
                });
                var error = errors.FirstOrDefault(value => value != null);
                if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
                token.ThrowIfCancellationRequested();
            }
            finally
            {
                var pending = _Pending(presenter);
                pending.GetType().GetMethod("Clear").Invoke(pending, null);
                ((IGameplayView)typeof(GameplayPresenter).GetField("_gameplayView",
                    BindingFlags.NonPublic | BindingFlags.Instance).GetValue(presenter)).DisableAllInteraction();
            }

            UniTask Invoke(string name, params object[] arguments) => (UniTask)typeof(GameplayPresenter)
                .GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(presenter, arguments);
        }

        private static ICollection _Pending(GameplayPresenter presenter) =>
            (ICollection)typeof(GameplayPresenter).GetField("_pendingGameCommands",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(presenter);

        private static void _AddEvent(Setup setup, IGameEvent gameEvent) =>
            ((List<IGameEvent>)typeof(GameplayManager).GetField("_gameEvents",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(setup.Model)).Add(gameEvent);

        private static UniTask<Exception> _Supervise(Func<UniTask> run, CancellationTokenSource lifetime,
            BattleFlowKind flowKind, bool completesBattle = false)
            => (UniTask<Exception>)typeof(GameplayPresenter)
                .GetMethod("_RunBattleFlow", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { run, lifetime, flowKind, completesBattle });
        private static async UniTask _Wait(Func<bool> condition)
        {
            for (var i = 0; i < 100 && !condition(); i++) await UniTask.NextFrame();
            Assert.That(condition(), Is.True, "流程應在期限內完成");
        }
        private static async UniTask _Cancel(UniTask task)
        { try { await task; } catch (OperationCanceledException) { } }
        private sealed class Setup
        {
            public readonly GameplayManager Model;
            public readonly ICardEntity Card;
            public readonly CardSelectionDraft Draft;
            public readonly GameplayPresenter Presenter;
            public readonly View View;
            public readonly Selection Selection;
            public readonly Warning Warning;
            public Setup(GameplayManager model, ICardEntity card, CardSelectionDraft draft,
                GameplayPresenter presenter, View view, Selection selection, Warning warning)
            { Model = model; Card = card; Draft = draft; Presenter = presenter; View = view; Selection = selection; Warning = warning; }
        }
        [UnityTest]
        public IEnumerator VictoryCompletion_WaitsForContinueAndPreservesSnapshot() => UniTask.ToCoroutine(async () =>
        {
            var setup = _Create();
            using var lifetime = new CancellationTokenSource();
            var win = new WinResultWorker();
            _SetResultPresenter(setup.Presenter, "_gameResultWinPresenter", win);
            var completion = new AllyBattleCompletion(Guid.NewGuid(), 17, 4,
                new[] { new CardInstanceChangeSet(Guid.NewGuid(), default) });
            var run = _PresentResult(setup.Presenter, new BattleResult(true, completion.Some()), lifetime.Token).Preserve();
            try
            {
                Assert.That(win.RunCount, Is.EqualTo(1));
                Assert.That(run.Status, Is.EqualTo(UniTaskStatus.Pending));
                win.Continue.TrySetResult(new GameplayWinResult());
                var result = await run;
                Assert.That(result.Result, Is.TypeOf<GameplayWinResult>());
                Assert.That(result.AllyCompletion.ValueOr((AllyBattleCompletion)null), Is.SameAs(completion));
            }
            finally { lifetime.Cancel(); }
        });

        [UnityTest]
        public IEnumerator VictoryCompletion_CancellationDoesNotReturnResult() => UniTask.ToCoroutine(async () =>
        {
            var setup = _Create();
            using var lifetime = new CancellationTokenSource();
            var win = new WinResultWorker();
            _SetResultPresenter(setup.Presenter, "_gameResultWinPresenter", win);
            var completion = new AllyBattleCompletion(Guid.NewGuid(), 17, 4, Array.Empty<CardInstanceChangeSet>());
            var run = _PresentResult(setup.Presenter, new BattleResult(true, completion.Some()), lifetime.Token).Preserve();
            lifetime.Cancel();
            var canceled = await run.SuppressCancellationThrow();
            Assert.That(canceled.IsCanceled, Is.True);
            Assert.That(canceled.Result, Is.Null);
        });

        [UnityTest]
        public IEnumerator DefeatCompletion_HasNoPersistentOutput() => UniTask.ToCoroutine(async () =>
        {
            foreach (var reaction in new[] { LoseReactionType.Retry, LoseReactionType.Restart, LoseReactionType.Quit })
            {
                var setup = _Create();
                _SetResultPresenter(setup.Presenter, "_gameResultLosePresenter", new LoseResultWorker(reaction));
                var result = await _PresentResult(setup.Presenter,
                    new BattleResult(false, Option.None<AllyBattleCompletion>()), CancellationToken.None);
                Assert.That(result.Result, Is.EqualTo(new GameplayLoseResult(reaction)));
                Assert.That(result.AllyCompletion.HasValue, Is.False);
            }
        });

        [UnityTest]
        public IEnumerator InconsistentCompletion_IsRejectedBeforeOpeningResultPanel() => UniTask.ToCoroutine(async () =>
        {
            var setup = _Create();
            var win = new WinResultWorker();
            _SetResultPresenter(setup.Presenter, "_gameResultWinPresenter", win);
            foreach (var battle in new[]
            {
                new BattleResult(true, Option.None<AllyBattleCompletion>()),
                new BattleResult(false, new AllyBattleCompletion(Guid.NewGuid(), 17, 4,
                    Array.Empty<CardInstanceChangeSet>()).Some())
            })
            {
                Exception failure = null;
                try { await _PresentResult(setup.Presenter, battle, CancellationToken.None); }
                catch (InvalidOperationException error) { failure = error; }
                Assert.That(failure, Is.TypeOf<BattleCompletionOutcomeMismatchException>());
                var mismatch = (BattleCompletionOutcomeMismatchException)failure;
                Assert.That(mismatch.IsAllyWin, Is.EqualTo(battle.IsAllyWin));
                Assert.That(mismatch.HasCompletion, Is.EqualTo(battle.AllyCompletion.HasValue));
            }
            Assert.That(win.RunCount, Is.Zero);
        });

        [UnityTest]
        public IEnumerator Run_AfterContinueWaitsForCharacterCleanupAndPropagatesFailure() => UniTask.ToCoroutine(async () =>
        {
            var setup = _Create();
            using var lifetime = new CancellationTokenSource();
            var deck = UnityEngine.ScriptableObject.CreateInstance<DeckScriptable>();
            var stage = new GameStageSetting("cleanup", 1,
                new AllyInstance(Guid.NewGuid(), "ally", 0, 30, 30, 3, 3, new List<CardInstance>(), 5),
                new EnemyData
                {
                    SelectedCardMaxCount = 0,
                    PlayerData = new PlayerData { NameKey = "enemy", InitialHealth = 0, MaxHealth = 30, MaxEnergy = 3, Deck = deck }
                });
            typeof(GameplayManager).GetField("_gameStageSetting", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(setup.Model, stage);
            _SetResultPresenter(setup.Presenter, "_uiPresenter", new UIWorker(() => { }));
            var win = new WinResultWorker();
            _SetResultPresenter(setup.Presenter, "_gameResultWinPresenter", win);
            var cleanup = new UniTaskCompletionSource();
            var cleanupStarted = false;
            setup.View.Cleanup = () => { cleanupStarted = true; return cleanup.Task; };
            var run = setup.Presenter.Run(lifetime.Token).Preserve();
            try
            {
                await _Wait(() => win.RunCount == 1);
                Assert.That(run.Status, Is.EqualTo(UniTaskStatus.Pending));
                win.Continue.TrySetResult(new GameplayWinResult());
                await _Wait(() => cleanupStarted);
                Assert.That(run.Status, Is.EqualTo(UniTaskStatus.Pending), "角色清理未完成不能交出勝利結果");
                var expected = new InvalidOperationException("測試角色清理失敗");
                cleanup.TrySetException(expected);
                Exception actual = null;
                try { await run; }
                catch (InvalidOperationException error) { actual = error; }
                Assert.That(actual, Is.SameAs(expected));
            }
            finally
            {
                lifetime.Cancel();
                cleanup.TrySetResult();
                try { await run; } catch (Exception) { }
                UnityEngine.Object.DestroyImmediate(deck);
            }
        });

        [UnityTest]
        public IEnumerator VictoryCompletion_PanelExceptionPropagatesWithoutResult() => UniTask.ToCoroutine(async () =>
        {
            var setup = _Create();
            var win = new WinResultWorker();
            _SetResultPresenter(setup.Presenter, "_gameResultWinPresenter", win);
            var completion = new AllyBattleCompletion(Guid.NewGuid(), 17, 4, Array.Empty<CardInstanceChangeSet>());
            var run = _PresentResult(setup.Presenter, new BattleResult(true, completion.Some()), CancellationToken.None);
            var expected = new InvalidOperationException("測試勝利面板失敗");
            win.Continue.TrySetException(expected);
            Exception actual = null;
            try { await run; }
            catch (InvalidOperationException error) { actual = error; }
            Assert.That(actual, Is.SameAs(expected));
        });

        private static UniTask<GameplayResultCommand> _PresentResult(
            GameplayPresenter presenter, BattleResult result, CancellationToken token)
            => (UniTask<GameplayResultCommand>)typeof(GameplayPresenter)
                .GetMethod("_PresentResult", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(presenter, new object[] { result, token });

        private static void _SetResultPresenter(GameplayPresenter presenter, string field, object value)
            => typeof(GameplayPresenter).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(presenter, value);

        private sealed class WinResultWorker : IGameResultWinPresenter
        {
            public int RunCount;
            public readonly UniTaskCompletionSource<GameplayWinResult> Continue = new();
            public UniTask<GameplayWinResult> Run(CancellationToken token)
            {
                RunCount++;
                return Continue.Task.AttachExternalCancellation(token);
            }
        }

        private sealed class LoseResultWorker : IGameResultLosePresenter
        {
            private readonly LoseReactionType _reaction;
            public LoseResultWorker(LoseReactionType reaction) => _reaction = reaction;
            public UniTask<GameplayLoseResult> Run(CancellationToken token)
                => UniTask.FromResult(new GameplayLoseResult(_reaction));
        }

        private sealed class Selection : ICardSelectionFlow
        {
            public int RunCount;
            public bool Exited;
            public readonly UniTaskCompletionSource<CardSelectionPresentationResult> Result = new();
            public async UniTask<CardSelectionPresentationResult> RunSubSelection(IGameplayModel model,
                CardSelectionDraft draft, CancellationToken token)
            {
                RunCount++;
                try { return await Result.Task.AttachExternalCancellation(token); }
                finally { Exited = true; }
            }
        }

        private sealed class Warning : IWarningPopupPresenter
        {
            public int RunCount;
            public string Message;
            public UniTaskCompletionSource Closed;
            public async UniTask Run(string message, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                RunCount++;
                Message = message;
                if (Closed != null) await Closed.Task.AttachExternalCancellation(token);
            }
        }
        private sealed class UIWorker : IUIPresenter
        {
            private readonly Action _onRun;
            public UIWorker(Action onRun) => _onRun = onRun;
            public UniTask Run(CancellationToken token)
            {
                _onRun();
                return UniTask.WaitUntilCanceled(token);
            }
        }

        private sealed class View : IGameplayView
        {
            public Func<UniTask> Cleanup;
            public int RestoreCount;
            public int RenderCount;
            public Action OnRender;
            public Action OnRestore;
            public bool Disabled;
            public CardCollectionInfo Hand;
            public readonly List<IGameEvent> Events = new();
            public IEnumerable<ISelectableView> SelectableViews => Array.Empty<ISelectableView>();
            public ISelectableView BasicSelectableView => null;
            public DeckCardView DeckCardView => null;
            public GraveyardCardView GraveyardCardView => null;
            public EnemySelectedCardView EnemySelectedCardView => null;
            public AllCardDetailPanel DetailPanel => null;
            public SingleCardDetailPopupPanel SinglePopupPanel => null;
            public FocusCardDetailView FocusCardDetailView => null;
            public ICardSelectionPanel CardSelectionPanel => null;
            public IWarningPopupPanel WarningPopupPanel => null;
            public void Init(IGameViewModel model, IGameplayActionReciever receiver, IGameplayModel watcher,
                LocalizeLibrary library, DispositionLibrary disposition) { }
            public void Render(IReadOnlyCollection<IGameEvent> events, IGameplayActionReciever receiver)
            {
                RenderCount++; Events.AddRange(events);
                foreach (var gameEvent in events)
                {
                    if (gameEvent is PlayerExecuteStartEvent { Faction: Faction.Ally }) Disabled = false;
                    if (gameEvent is PlayerExecuteEndEvent) Disabled = true;
                }
                OnRender?.Invoke();
            }
            public void DisableAllHandCards() => Disabled = true;
            public void DisableAllInteraction() => Disabled = true;
            public void RestorePlayerInteraction(CardManagerInfo manager, CardCollectionInfo hand)
            { RestoreCount++; Hand = hand; Disabled = false; OnRestore?.Invoke(); }
            public UniTask DisposeCharacterViews() => Cleanup?.Invoke() ?? UniTask.CompletedTask;
        }
    }
}
