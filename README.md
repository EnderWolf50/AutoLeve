# AutoLeve

自動批次完成生產理符的 Dalamud plugin，目標是台服（遊戲 7.3、Dalamud API 13）。

選定理符發行人、理符委託人和一張生產或漁師理符後，AutoLeve 會重複「向發行人接取 → 向委託人交貨 → 完成任務」，直到受理限額用完、交貨道具不足，或你按下停止。成品要自己先做好放在背包裡。

## 使用方式

1. 站在理符發行人和委託人之間（兩者都要在互動距離內）。
2. `/autoleve` 開啟視窗。
3. 選中發行人，按「理符發行人」那一列的「設為目前目標」；委託人同理。
4. 從清單選一張理符。清單只列出目前區域發行、需要交貨的理符（八種生產職與漁師），會標出交貨道具和持有數量。
5. 按「開始」。`/autoleve stop` 或視窗裡的「停止」隨時中止；切換區域也會自動停止。

執行期間，AutoLeve 會自動點過對話（Talk）、對所有確認框（SelectYesno）按「是」、填入並交出 Request 視窗的道具、按下任務完成（JournalResult）。有重複交貨的理符，背包還夠一份時選「繼續交貨」，不夠就選「結束任務」。

## 來源與授權

流程取自 [Daily Routines](https://github.com/Dalamud-DailyRoutines/DailyRoutines)（AtmoOmen）的 `AutoLeveQuests` 模組，以 2024-07 的 AGPL-3.0 公開快照為藍本重寫成獨立 plugin。本專案同樣以 AGPL-3.0 授權，見 `LICENSE`。
