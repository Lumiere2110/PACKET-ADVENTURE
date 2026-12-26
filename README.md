# PACKET ADVENTURE

ネットワークの仕組みを、未来都市の探索・機器の操作・通信の観察で学ぶ 3D アドベンチャーゲーム（Unity 6）。

小型ロボットになって、8つの地区が1つのネットワークでつながった都市を歩き、PC・スイッチ・ルーター・サーバー・ファイアウォールを自分で操作します。画面を飛ぶ光るカプセルは演出ではなく、内部のシミュレーターが1フレームずつ処理した結果です。設定を変えれば、パケットの通り道も結果も変わります。

![PC-A から ping を送っているところ](docs/screenshot.png)

## 遊び方

- **ブラウザ**：<https://lumiere2110.github.io/PACKET-ADVENTURE/>（PC用。読み込みは約20MB、進み具合はそのブラウザに保存）
- **Windows**：[Releases](https://github.com/Lumiere2110/PACKET-ADVENTURE/releases/latest) の `PACKET-ADVENTURE-Windows.zip` を展開し、`PacketAdventure.exe` を起動します。自分でビルドする方法は下の「開発」にあります。

| 操作 | キー |
|---|---|
| 移動・ダッシュ・ジャンプ | WASD・Shift・Space |
| カメラ・距離 | マウス（または矢印キー、右ドラッグ）・ホイール |
| 調べる・話す | E |
| スキャン | F |
| ネットワーク情報（ミッション・通信記録・図鑑・地図・ロボット） | Tab |
| ヒント・確認問題に答える | H・Q |
| 通信の一時停止・1ステップ・速さ・最後まで | P・N・O・L |
| パケットをカメラで追う | V |
| メニュー | Esc |

- **探索・ミッション**：メイン17件・サブ11件。メインを進めると地区が開通します。
- **実験モード**：用意した8種類のネットワークで、ケーブルの切断・遅延・損失・帯域・経路・ルールを変えて試します。
- **構築モード**：機器を置いてつなぎ、自分のネットワークを作ります。IPと経路の自動設定、全端末の疎通テストつき。

## シミュレーターが再現していること

- L2：MACアドレス学習、フラッディング、ハブ、VLAN（アクセス・802.1Qトランク）、無線の到達範囲、ブロードキャストストーム
- L3：ARP（再試行つき）、サブネット判定、最長一致・メトリック、TTL、ICMP エラー通知、静的NAT・NAPT
- L4：UDP、TCP（3ウェイハンドシェイク、番号と確認応答、ウィンドウ、再送、高速再送、切断）
- L7：DNS、DHCP（DISCOVER〜ACK）、HTTP、HTTPS（証明書の名前の確認）、ステートフルなファイアウォール
- 回線：遅延・損失・帯域・送信待ちのあふれ

学習用に簡略化しているもの：TCP の輻輳制御と受信ウィンドウ通知、TLS の手順の細部と実際の暗号計算、DNS の階層とキャッシュ、DHCP のリース期限、ハブの半二重衝突、STP、動的ルーティング、IPv6。設定変更のときは ARP の記録をまとめて消します。

## 構成

| 場所 | 内容 |
|---|---|
| `Assets/PacketAdventure/Core` | ネットワークの処理（純C#・Unity非依存）。`NetworkSystem` `SwitchSystem` `RouterSystem` `NatSystem` `FirewallSystem` `TcpSystem` `ServerSystem` `CommSystem` |
| `Assets/PacketAdventure/Content` | 都市の構成、ミッションと判定、図鑑、住民、隠しデータ、実験の一覧（純C#） |
| `Assets/PacketAdventure/Runtime` | 3D・操作・画面。`ObservationSystem` が Core の結果を読んで可視化する |
| `Assets/PacketAdventure/Editor` | 描画設定とビルド |
| `Tests.DotNet` | Core・Content のテスト。全ミッションを最初から最後まで解く |

増やし方は [docs/EXTENDING.md](docs/EXTENDING.md)。

## 開発

Unity 6000.6.3f1。モデル・音・画面はすべてコードで作っており、外部アセットは日本語フォントだけです。

```powershell
dotnet test Tests.DotNet
```

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\run-hidden.ps1 1800 "C:\Program Files\Unity\Hub\Editor\6000.6.3f1\Editor\Unity.exe" -batchmode -quit -projectPath . -logFile Logs\build.log -executeMethod PacketAdventure.EditorTools.ProjectSetup.BuildWindows
```

ビルドから自動プレイでの動作確認までまとめて行うには `tools/play-check.sh`（Git Bash）。ゲームは見えないデスクトップで動くので、画面もマウスも奪いません。確認だけなら次のとおり（セーブには触りません）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\run-hidden.ps1 240 Builds\Windows\PacketAdventure.exe -pa-autoshot "$PWD\Logs\shots"
```

ブラウザ版は `ProjectSetup.BuildWebGL`（`-buildTarget WebGL`）でビルドし、`tools/publish-web.sh` で `gh-pages` ブランチへ出します。

## ライセンス表記

同梱フォント Noto Sans JP：SIL Open Font License 1.1（`Assets/PacketAdventure/Resources/Fonts/NotoSansJP-OFL.txt`）
