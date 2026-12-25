# PACKET ADVENTURE — AI エージェント向けの決まり

ネットワークの仕組みを学ぶ三人称3Dゲーム（Unity 6000.6.3f1 / URP / UI Toolkit）。構成は `README.md`、増やし方は `docs/EXTENDING.md`。

- `Core` と `Content` は純 C#（UnityEngine を使わない）。通信の処理は Core だけで行い、`Runtime` は結果を読んで表示する。見た目に合わせて計算結果を変えない。
- ネットワークの説明は正確に。簡略化したことは README の一覧に書く。
- 画面の文は日本語。文字は同梱フォント（Noto Sans JP）にあるものだけ。
- モデル・音・画面はコードで作る。外部のアセット・パッケージ・ライブラリを足さない。
- 空間に浮かぶ文字は `WorldLabel` を付ける（重なりは `LabelDirector` が防ぐ）。
- ブラウザ版では `Cursor.lockState` が当てにならない。`GameManager.MouseLocked` を使う。スレッドも使えない。
- セーブデータ（`Progress`）の既存の項目名を変えない・消さない。
- テストは `Tests.DotNet`（NUnit）。ミッションを足したら `MissionTests.cs` の `Solutions` に解き方も足す。テストを通すために判定をゆるめない。
- 新しい `.cs` に `.meta` は書かない（Unity が作る）。commit・push・公開はしない。
