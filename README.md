# vTool

vToolは、マイクやPCの音に合わせてPNGキャラクターを動かせる、Windows向けの配信支援アプリです。

画像1枚を選び、使うマイクを選ぶだけで始められます。必要になったら、口パク、まばたき、表情、ホットキーを後から追加できます。

## 配布状況

[v3.0.1 正式版](https://github.com/heconis/vTool/releases/tag/v3.0.1)をGitHubで公開しています。

- [BOOTHからダウンロード](https://booth.pm/ja/items/4396248)
- [GitHub Releasesからダウンロード](https://github.com/heconis/vTool/releases)
- 対応OS: Windows 11 64-bit
- 正式サポート外: Windows 10、ARM64、ポータブル版

v3.0.1の配布ファイルにはコード署名がありません。Windows Defender SmartScreenが表示される場合があります。BOOTHまたはこのリポジトリのGitHub Releasesから入手し、必要に応じてリリースに添付した`SHA256SUMS.txt`でファイルを確認してください。

## かんたんな始め方

1. `vTool-Setup.exe`をダウンロードして実行します。
2. 初回画面で、表示したいPNG画像を1枚選びます。
3. 使用するマイクを選び、声への反応を確認します。
4. `この設定で始める`を押すと、キャラクター画面が表示されます。

キャラクター画面では、ドラッグで位置を、マウスホイールで大きさを変更できます。画面をダブルクリックすると、OBSへ映り込まない別ウィンドウで設定が開きます。

詳しい操作とOBSへの取り込み方法は[利用ガイド](docs/user-guide.md)を参照してください。

## 主な機能

- 画像1枚とマイクだけで完了する初回セットアップ
- マイク、PC全体の音、指定したアプリの音への反応
- 明暗、ジャンプ、3段階の口パク、自動まばたき、呼吸
- 自由に追加・並べ替えできる表情
- 表情追加時の`Alt + 数字`ホットキー自動割り当て
- OBSゲームキャプチャ向けの背景透過
- OBS用キャラクター画面と分離された設定画面
- 旧vTool v2.31設定の引き継ぎ
- 設定を維持するインストールとアプリ内アップデート

## OBSで使用する

OBSの`ソース`から`ゲームキャプチャ`または`ウィンドウキャプチャ`を追加し、`vTool - キャラクター`を選びます。

背景を透過する場合は、vToolの`背景・表示`で`透過`を選び、OBSのゲームキャプチャで`透過を許可`を有効にしてください。vToolの画面上では背景が黒く見えますが、OBSでは透明として合成されます。

## 設定とアップデート

- 設定を開く: キャラクター画面をダブルクリック、またはタスクトレイのvToolアイコンを右クリック
- 位置変更: キャラクターをドラッグ
- 大きさ変更: キャラクター上でマウスホイール
- 表情切り替え: 初期状態では`Alt + 1`から順に割り当て
- アップデート: 起動時は確認だけを行い、設定画面で同意した場合だけ適用・再起動

設定、登録画像の管理用コピー、ログは`%LocalAppData%\vTool`へ保存します。音声や登録画像を開発者のサーバーへ送信することはありません。

## アンインストール

Windows 11の`設定` → `アプリ` → `インストールされているアプリ`からvToolをアンインストールします。

再インストール時に復元できるよう、設定は`%LocalAppData%\vTool`へ残ります。完全に削除する場合は、vToolを終了・アンインストールした後にこのフォルダーを削除してください。旧vToolの`settings.db`と、登録元のPNG画像は削除しません。

## 開発

vTool v3はC#、.NET 10 LTS、WPF、Direct3D 11で開発しています。

```powershell
dotnet restore vTool.sln
dotnet build vTool.sln --configuration Release --no-restore
dotnet test vTool.sln --configuration Release --no-build
dotnet run --project src/VTool.App/VTool.App.csproj
```

製品の設計と開発方針は[設計ドキュメント一覧](docs/README.md)を参照してください。

## ポリシー

- [利用ガイド](docs/user-guide.md)
- [プライバシーポリシー](PRIVACY.md)
- [セキュリティポリシー](SECURITY.md)
- [Third-party notices](THIRD_PARTY_NOTICES.md)
- [公式版と派生版の表示方針](TRADEMARKS.md)
- [Code signing policy](CODE_SIGNING_POLICY.md)

vToolのソースコードとheconisが作成した関連文書は[MIT License](LICENSE)で公開しています。

Copyright (c) 2026 heconis
