# Technical spikes

このディレクトリには、本実装へ入る前に技術的な成立性とリスクを確認するための破棄可能な試作を置く。

## VTool.TechnicalSpike

.NET 10／WPFの標準ウィンドウ、Direct3D 11のキャプチャ用アルファ、独立した設定ウィンドウ、NAudioによるマイクとPC全体音声、Velopackによる配布を検証する。

```powershell
dotnet tool restore
dotnet test vTool.sln --configuration Release
dotnet run --project spikes\VTool.TechnicalSpike\VTool.TechnicalSpike.csproj --configuration Release
```

操作:

- 出力ウィンドウをダブルクリック: 設定画面を開く
- クライアント領域をドラッグ: キャラクターを移動
- マウスホイール: キャラクターを拡大・縮小
- マイクへ話す: 明るさ、ジャンプ、口を切り替える
- 設定維持テスト: 任意の文字を保存し、更新後も同じ値と識別子が残ることを確認する
- GitHub Releases更新テスト: `更新を確認`後、利用者がボタンを押した場合だけ更新する

透過背景の技術検証では、出力画面自体は黒く表示される。OBSではゲームキャプチャを追加し、`透過を許可`を有効にする。

GitHubリポジトリが非公開の間は、更新テスト用のアクセストークンを`VTOOL_UPDATE_TEST_TOKEN`環境変数から一時的に受け取る。トークンをアプリや設定ファイルへ保存しない。公開リポジトリへ移行した製品版ではトークンを使用しない。

検証結果と未実施項目は[技術検証結果](../docs/architecture/technical-validation.md)を参照する。
