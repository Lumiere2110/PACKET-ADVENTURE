# 増やし方

## ミッション
`Content/Missions.cs` の `All` に1件足す。

- `Fault`：正常な都市に起こす障害。受注すると「正常＋この障害」に都市が組み直される。
- `Steps`：目標。判定は `MissionContext` を使う。`Did(...)` はプレイヤーが実行した通信、`Seen` は開いた画面（`"r1:routes"` など）、`Ping` / `Http` / `Probe` は都市の複製で試した結果（正しい直し方が複数あっても判定できる）。
- `Tests.DotNet/MissionTests.cs` の `Solutions` に解き方を足す。足し忘れるとテストが失敗する。

## 図鑑・住民・隠しデータ
`Content/Pedia.cs` の表に1行足す。隠しデータは1地区3つ（テストで確認）。

## 機器・地区
都市の構成は `Content/City.cs` の `Healthy()`。機器の種類を増やすときは `DeviceKind`、`Runtime/Models.cs`（見た目）、`Runtime/DevicePanel.cs`（タブ）に足す。

## プロトコル
`Core/ServerSystem`（待ち受ける側）と `CommSystem`（始める側）に足し、`Runtime/Art.cs` の `Protocol` で色を決める。

## 実験
`Content/City.cs` の `Presets.All` に足す。
