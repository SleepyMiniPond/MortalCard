using System;
using MortalGame.Exceptions;
using MortalGame.GameData;
using System.Linq;

namespace MortalGame.GameModel
{

    public class PlayerBuffEffectCommandHandler : IEffectCommandHandler
    {
        public CommandApplyResult Handle(TriggerContext context, IEffectCommand command, IEffectQueueContext queue)
        {
            return command switch
            {
                AddPlayerBuffEffectCommand c => _HandleAdd(context, c),
                RemovePlayerBuffEffectCommand c => _HandleRemove(context, c),
                ModifyPlayerBuffLevelEffectCommand c => _HandleModify(context, c),
                _ => throw new UnsupportedInputTypeException(typeof(PlayerBuffEffectCommandHandler), command.GetType())
            };
        }

        private static CommandApplyResult _HandleAdd(TriggerContext context, AddPlayerBuffEffectCommand c)
        {
            // 動態回合數可能為 0；不建立會在同一次觀察更新立即移除的 Buff 與新增事件。
            if (c.NewBuff.IsExpired())
                return CommandApplyResult.Empty;

            var playerTarget = new PlayerTarget(c.Target);
            var addResult = c.Target.BuffManager.AddBuff(c.NewBuff);
            var resultAction = new AddPlayerBuffResultAction(context.Action.Source, playerTarget, addResult);
            var reactorEvents = context.Model.ObserveDerivedAction(context, resultAction);
            var buffEvent = new AddPlayerBuffEvent(c.Target.Faction, addResult.PlayerBuff.ToInfo(context.Model));
            return new CommandApplyResult(resultAction.WrapAsEnumerable(), reactorEvents.Append(buffEvent));
        }

        private static CommandApplyResult _HandleRemove(TriggerContext context, RemovePlayerBuffEffectCommand c)
        {
            if (!c.Target.BuffManager.Buffs.Contains(c.ExistBuff))
                return CommandApplyResult.Empty;

            var playerTarget = new PlayerTarget(c.Target);
            var removeResult = c.Target.BuffManager.RemoveBuff(c.ExistBuff);
            var resultAction = new RemovePlayerBuffResultAction(context.Action.Source, playerTarget, removeResult);
            var reactorEvents = context.Model.ObserveDerivedAction(context, resultAction);
            var buffEvent = new RemovePlayerBuffEvent(c.Target.Faction, c.ExistBuff.ToInfo(context.Model));
            return new CommandApplyResult(resultAction.WrapAsEnumerable(), reactorEvents.Append(buffEvent));
        }

        private static CommandApplyResult _HandleModify(TriggerContext context, ModifyPlayerBuffLevelEffectCommand c)
        {
            if (!c.Target.BuffManager.Buffs.Any(buff => buff.PlayerBuffDataId == c.BuffId))
                return CommandApplyResult.Empty;

            var playerTarget = new PlayerTarget(c.Target);
            var modifyResult = c.Target.BuffManager.ModifyBuffLevel(c.BuffId, c.DeltaLevel);
            var resultAction = new ModifyPlayerBuffLevelResultAction(context.Action.Source, playerTarget, modifyResult);
            var reactorEvents = context.Model.ObserveDerivedAction(context, resultAction);
            var buffEvent = new ModifyPlayerBuffLevelEvent(
                c.Target.Faction,
                c.Target.BuffManager.Buffs.First(b => b.PlayerBuffDataId == c.BuffId).ToInfo(context.Model));
            return new CommandApplyResult(resultAction.WrapAsEnumerable(), reactorEvents.Append(buffEvent));
        }
    }

}
