# MortalGame AI 專案指令

## 🌍 語言要求
**重要：本專案的所有文件必須使用台灣繁體中文撰寫**
- 所有新建立的文件必須使用繁體中文
- 所有注釋、說明、文檔都需要繁體中文
- 保持專業的技術文件寫作風格

---

## 🚨 關鍵：工作前必讀

### 必讀文件

開始分析或修改前，先閱讀 [AI 工作指南](https://github.com/SleepyMiniPond/MortalCard/wiki/AI_WorkOutline)、[編程規範](https://github.com/SleepyMiniPond/MortalCard/wiki/Coding_Standards)與[系統架構](https://github.com/SleepyMiniPond/MortalCard/wiki/SystemArchitecture)。檢查 Git 狀態與[開放的 Issue](https://github.com/SleepyMiniPond/MortalCard/issues?q=is%3Aissue+is%3Aopen)，並從相關 Issue 接續工作。其他領域文件見 [Wiki 文件索引](https://github.com/SleepyMiniPond/MortalCard/wiki/AI_Notes_Index)。

## 專案背景

### Unity 卡牌遊戲 - MortalGame
- **架構**：Model、View、Presenter 分工
- **技術堆疊**：Unity C#、Option 模式、UniRx、Odin Inspector、Record 類型
- **設計模式**：三層架構 (Data→Instance→Entity)

---

### 核心目錄結構
```
MortalGame/
└── Assets/Scripts/
    ├── GameModel/          # 核心遊戲邏輯層
    ├── GameView/           # 視覺呈現層
    ├── UI/                 # 使用者介面
    ├── GameData/           # 遊戲資料定義
    ├── Scene/              # 場景管理
    └── LevelMap/           # 關卡地圖系統
```

### 主要技術特色
- **現代 C# 功能**：Record 類型、Option 模式、UniRx 響應式程式設計
- **三層設計**：ScriptableObject→執行時實例→戰鬥實體
- **編輯器整合**：Odin Inspector 提供設計師友善工作流程

---

**重要提醒**：這個 AI 文件系統是關鍵專案資產。每次貢獻都要維護其品質與完整性。必讀檔案包含避免錯誤並確保高品質輸出的重要背景。

---

## 📝 AI 草稿與記憶規則

- 製作中的臨時設計、分析草稿、短期筆記請放在 `.agents/working/`
- 正式系統文件維護於 GitHub Wiki，任務進度維護於 GitHub Issues。
- `.agents/working/` 內容不需要永久留存，也不應納入 git
- 長期協作偏好與 AI 工作記憶請記錄在 `.agents/memory.md`

## 🧭 Git 工作偏好

- 除非使用者明確要求，禁止主動 `git add`、stage 或 commit
- 使用者會一邊檢查 change，一邊自行把看完的內容加入 stage
- 若發現檔案已 staged，不要自動 unstage；視為使用者已檢查或正在整理
- 完成工作時只回報變更內容、驗證結果與目前 git 狀態

---

## 🪜 Issue 進度與跨對話續接

- GitHub Issue 是任務進度的唯一來源。每次推進、完成驗證或收到使用者確認後，更新對應 Issue 的狀態、最近完成、目前步驟、下一步、驗證結果與待確認事項，再回報進度。
- 使用者要求逐步執行時，只處理目前步驟。交付時回報「目前完成第 N 個工作，下一步是第 N+1 個工作」，附驗證結果與待確認事項。
- AI 完成實作與驗證後先標示「待使用者確認」。收到確認後才標為「已完成」、推進下一步，或於整項驗收完成後關閉 Issue。
- 獨立的衍生工作另開 Issue，互相連結並說明範圍與插入順序。步驟順序有變動時，同步修正目前步驟與下一步。
- 新對話從相關 Issue 的狀態、驗證結果與待確認事項續接。臨時草稿可留在本機，必要決策與進度記錄於 Issue。

---

## 🔄 Unity Script 修改後的強制流程

**每當修改了 `Assets/Scripts/` 底下的任何 `.cs` 檔案，必須在回應結束前執行以下步驟：**

1. 若有**新建** `.cs` 檔案，先使用目前可用的 Unity 工具刷新 AssetDatabase，確保 Unity 完成掃描與 import
2. 使用目前可用的 Unity 編譯工具觸發 Unity 重新編譯
3. 若編譯有 **error**：立即修正所有錯誤，再次 recompile 直到 0 error 為止
4. 若編譯有 **warning**：回報給使用者，但不強制修正
5. 編譯成功（0 error）後才算完成該次修改任務

**禁止在有 compile error 的狀態下結束對話。**

---

**系統版本**：v1.6
**最後更新**：2026-11-29
**維護狀態**：🟢 活躍
