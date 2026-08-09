# vTool

vToolは、キャラクター画像をマイクなどの音声へ反応させ、口パクや簡単な動きとして表示するWindows向けデスクトップアプリです。

現在、このリポジトリでは旧版を全面刷新した`vTool v3.0.0`を開発しています。Windows 11向けの公開テスト版をGitHub Releasesで配布しています。

## ダウンロード

- [最新の公開テスト版 v3.0.0-beta.7](https://github.com/heconis/vTool/releases/tag/v3.0.0-beta.7)
- 対応環境: Windows 11 64-bit

`vTool-Setup.exe`をダウンロードして実行します。現在のベータ版は未署名のため、Windows Defender SmartScreenが表示される場合があります。配布元と同梱の`SHA256SUMS.txt`を確認してください。

アンインストールはWindows 11の`設定` → `アプリ` → `インストールされているアプリ`から行います。再インストールに備えて設定は`%LocalAppData%\vTool`へ残ります。完全に削除する場合は、vToolを終了・アンインストールした後にこのフォルダーを削除してください。

## v3の方針

- 画像1枚とマイクの選択だけで使い始められる
- 口パク、まばたき、表情を必要に応じて後から追加できる
- 設定画面をOBS用キャラクター画面と分離する
- Windows 11 64-bitを正式な動作対象とする
- C#、.NET 10 LTS、WPFで新規実装する
- BOOTHを主な利用者向け配布窓口とする
- GitHub Releasesを更新配布基盤として使用する
- ソースコードをMIT Licenseで公開する

## 現在の状態

要件・画面・技術方針と技術検証を終え、製品コードの基盤、初回セットアップ、OBS向けキャラクター出力、設定、表情とアニメーション、音声入力とホットキー、旧版設定の引き継ぎ、インストールと手動アップデートを実装しました。

現在の製品アプリでは、画像を1枚選び、Windowsのマイクを確認するだけでプロフィールを作成できます。選択画像は管理領域へコピーされ、セットアップ途中の再開、完了後のキャラクター表示、再起動後の復元にも対応しています。

キャラクター画面はDirect3D 11で描画し、OBSゲームキャプチャ向けの背景透過に対応しています。画面上のドラッグで位置を、ホイールで大きさを調整でき、ダブルクリックするとOBSへ映り込まない別ウィンドウで設定を開きます。

設定画面では、画像とマイクの変更、入力レベルの確認、明暗とジャンプ、背景色と透過、キャラクター配置の固定・リセットを自動保存で変更できます。設定を開けない場合の復旧用として、タスクトレイから設定表示と終了も行えます。

表情は自由に追加、名前変更、並べ替え、削除でき、追加時には`Alt + 数字`を自動割り当てします。表情ごとに通常、3段階の口パク、口を閉じた目閉じ、発話中の目閉じ画像を登録でき、不足している画像は近い状態へ自動的にフォールバックします。自動まばたきと呼吸モーションにも対応しています。

音声入力はマイク、PC全体の再生音、指定したアプリの音から選べます。周囲の音と普段の声による自動調整、3段階のしきい値を使った手動調整にも対応しています。表情切り替えと「設定を開く」のグローバルホットキーは任意の組み合わせへ変更・解除でき、アプリ内の重複やOS登録の競合を案内します。

## 開発

Windows 11と.NET 10 SDKを使用します。

```powershell
dotnet restore vTool.sln
dotnet build vTool.sln --configuration Release --no-restore
dotnet test vTool.sln --configuration Release --no-build
dotnet run --project src/VTool.App/VTool.App.csproj
```

製品アプリを起動すると、設定とログを`%LocalAppData%\vTool`へ保存します。旧版の`settings.db`は読み書きしません。

## ドキュメント

- [設計ドキュメント一覧](docs/README.md)
- [製品要件](docs/product-requirements.md)
- [技術スタックと配布構成](docs/architecture/technology-stack.md)
- [アプリケーション構成](docs/architecture/application-architecture.md)
- [実装計画](docs/development/implementation-plan.md)
- [リリース手順](docs/development/release-process.md)
- [プライバシーポリシー](PRIVACY.md)
- [Code signing policy](CODE_SIGNING_POLICY.md)
- [セキュリティポリシー](SECURITY.md)
- [旧版から読み取った仕様](docs/legacy-specification.md)

画面モックアップは設計確認用であり、正式な製品画像や同梱素材ではありません。外部素材とライセンスは[Third-party notices](THIRD_PARTY_NOTICES.md)で管理します。

## 旧版について

旧版のコードは設定移行と仕様確認に使用しますが、v3の公開ソースにはそのまま含めません。v3は旧版コードの移植ではなく、新しい技術構成で再実装します。

## ライセンス

vToolのソースコードとheconisが作成した関連文書は[MIT License](LICENSE)で公開します。

外部ライブラリと素材は[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)、公式版と派生版の表示方針は[TRADEMARKS.md](TRADEMARKS.md)を参照してください。

## Code signing policy

[Code signing policy](CODE_SIGNING_POLICY.md)では、正式なWindows向け配布物の生成・確認・署名経路を公開しています。

Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

Copyright (c) 2026 heconis
