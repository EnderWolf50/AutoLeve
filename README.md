# AutoLeve

自動批次完成生產理符的 Dalamud plugin，目標是台服（遊戲 7.3、Dalamud API 13）。

選定理符發行人、理符委託人和一張生產或漁師理符後，AutoLeve 會重複「向發行人接取 → 向委託人交貨 → 完成任務」，直到受理限額用完、交貨道具不足，或你按下停止。成品要自己先做好放在背包裡。

## 使用方式

1. 站在理符發行人和委託人之間（兩者都要在互動距離內）。
2. `/autoleve` 開啟視窗。
3. 選中發行人，按「理符發行人」那一列的「設為目前目標」；委託人同理。
4. 從清單選一張理符。清單只列出目前區域發行、需要交貨的理符（八種生產職與漁師），會標出交貨道具和持有數量。
5. 需要的話調整「執行次數」（0 表示直到受理限額或交貨道具用完），然後按「開始」。`/autoleve stop` 或視窗裡的「停止」隨時中止；切換區域也會自動停止。

執行期間，AutoLeve 會自動點過對話（Talk）、對所有確認框（SelectYesno）按「是」、填入並交出 Request 視窗的道具、按下任務完成（JournalResult）。有重複交貨的理符，背包還夠一份時選「繼續交貨」，不夠就選「結束任務」。

## 速度設定

- **對話框等待**（預設 300 ms，0–2000）：對話框出現後等這麼久才由 AutoLeve 處理，讓 YesAlready、TextAdvance 這類 plugin 先處理。沒裝這類 plugin 可以調到 0；和它們搶著點而出錯時調高。交貨視窗（Request）不論設定多少，至少等 1000 ms，因為兩個 plugin 同時填道具會讓視窗被關掉。
- **重試間隔**（預設 500 ms，100–3000）：同一個操作沒生效時，隔多久再試一次。第一次操作不等待；與 NPC 互動的重試至少間隔 1000 ms。

- **執行期間暫停 YesAlready 和 TextAdvance**（預設關閉）：開始時讓這兩個 plugin 暫停，停止或卸載 AutoLeve 時恢復，所有對話框改由 AutoLeve 處理，這時「對話框等待」可以調到 0。用的是兩者提供給其他 plugin 的暫停機制（`YesAlready.StopRequests`、`TextAdvance.StopRequests`），不會改動它們的設定。

兩個時間設定在執行中也能調整，立即生效；暫停選項只能在開始前切換。

## 來源與授權

流程取自 [Daily Routines](https://github.com/Dalamud-DailyRoutines/DailyRoutines)（AtmoOmen）的 `AutoLeveQuests` 模組，以 2024-07 的 AGPL-3.0 公開快照為藍本重寫成獨立 plugin。本專案同樣以 AGPL-3.0 授權，見 `LICENSE`。
