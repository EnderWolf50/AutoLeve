# AutoLeve

自動批次完成生產理符的 Dalamud plugin，目標是台服（遊戲 7.3、Dalamud API 13）。

選定理符發行人、理符委託人和一張生產或漁師理符後，AutoLeve 會重複「向發行人接取 → 向委託人交貨 → 完成任務」，直到受理限額用完、交貨道具不足，或你按下停止。成品要自己先做好放在背包裡。

## 使用方式

1. 站在理符發行人和委託人之間（兩者都要在互動距離內）。
2. `/autoleve` 開啟視窗。
3. 選中發行人，按「理符發行人」那一列的「設為目前目標」；委託人同理。
4. 從清單選一張理符。清單只列出目前區域發行、需要交貨的理符（八種生產職與漁師），會標出交貨道具和持有數量。
5. 需要的話調整「執行次數」（0 表示直到受理限額或交貨道具用完），然後按「開始」。`/autoleve stop` 或視窗裡的「停止」隨時中止；切換區域也會自動停止。

執行期間，AutoLeve 會暫停 YesAlready、TextAdvance，以及 Daily Routines 的「自動跳過對話」「自動提交物品」「自動完成任務」類模組（AutoTalkSkip、AutoRequestItemSubmit、AutoQuestComplete，只暫停已開啟的），停止後恢復，不會改動它們的設定。AutoLeve 會自動點過對話（Talk）、對所有確認框（SelectYesno）按「是」、填入並交出 Request 視窗的道具、按下任務完成（JournalResult）。有重複交貨的理符，背包還夠一份時選「繼續交貨」，不夠就選「結束任務」。

## 設定

開始按鈕上方一行：

- **執行次數**：做滿這個次數就停。0 表示直到受理限額或交貨道具用完。
- **動作等待**（預設 300 ms，0–2000）：對話框出現後等這麼久才由 AutoLeve 處理，讓其他會處理對話的 plugin 先處理。YesAlready、TextAdvance 和 Daily Routines 在執行期間已經暫停，通常調到 0 即可；和其他 plugin 搶著點而出錯時調高。

對話換頁、選單出現、道具選單出現這類新步驟都立即處理；同一個動作沒生效時，隔 500 ms 再試，與 NPC 互動沒反應時隔 300 ms 再試。

## 來源與授權

流程取自 [Daily Routines](https://github.com/Dalamud-DailyRoutines/DailyRoutines)（AtmoOmen）的 `AutoLeveQuests` 模組，以 2024-07 的 AGPL-3.0 公開快照為藍本重寫成獨立 plugin。本專案同樣以 AGPL-3.0 授權，見 `LICENSE`。
