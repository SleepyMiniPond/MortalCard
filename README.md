# MortalCard／MortalGame

Unity 回合制卡牌遊戲。專案資料夾名為 MortalCard，程式命名空間與文件使用 MortalGame。

工作進度見 [開放的 Issue](https://github.com/SleepyMiniPond/MortalCard/issues?q=is%3Aissue+is%3Aopen)，遷移前的完成紀錄見 [歷史已完成任務彙整](https://github.com/SleepyMiniPond/MortalCard/issues/9)。系統說明從 [Wiki 文件索引](https://github.com/SleepyMiniPond/MortalCard/wiki/AI_Notes_Index)進入。

## 開啟專案

1. 使用 Unity **6000.0.3f1** 開啟本目錄，等待套件還原與資產匯入；版本以 [ProjectVersion](ProjectSettings/ProjectVersion.txt) 為準。
2. 從 `Assets/Scenes/Main.unity` 啟動完整入口：選單 → 地圖 → 測試戰鬥。場景清單見 [EditorBuildSettings](ProjectSettings/EditorBuildSettings.asset)。
3. 修改 Card／Buff 資產後，執行 `MortalGame/遊戲內容/重新產生內容目錄`，再執行 `MortalGame → 驗證遊戲資料`。詳見 [資產製作規範](https://github.com/SleepyMiniPond/MortalCard/wiki/GameData_Asset_Guidelines)。

目前戰鬥採用兩個測試關卡，已接通勝利離場、同關重試和勝利後寫回。正式地圖、獎勵及磁碟存檔的限制見 [場景說明](https://github.com/SleepyMiniPond/MortalCard/wiki/Scene)。

## 開發導引

- 技術：C#、UniTask、UniRx、Option、Odin Inspector、URP；套件來源見 [manifest](Packages/manifest.json)。
- 分工：Model 管規則、View 管畫面、Presenter 協調，資料分為 Data → Instance → Entity；詳見 [系統架構](https://github.com/SleepyMiniPond/MortalCard/wiki/SystemArchitecture)。
- 驗證：Unity Test Runner 的 EditMode／PlayMode；歷史通過紀錄與本次驗證須分開閱讀。
- 協作：開始修改前閱讀 [AGENTS.md](AGENTS.md) 與 [AI 工作指南](https://github.com/SleepyMiniPond/MortalCard/wiki/AI_WorkOutline)。文件與註解使用台灣繁體中文。
