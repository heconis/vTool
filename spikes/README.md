# Technical spikes

このディレクトリには、本実装へ入る前に技術的な成立性とリスクを確認するための破棄可能な試作を置く。

## VTool.TechnicalSpike

.NET 10／WPF、透過PNG描画、独立した設定ウィンドウ、NAudioによるマイクとPC全体音声、Velopackによる配布を検証する。

```powershell
dotnet tool restore
dotnet test vTool.sln --configuration Release
dotnet run --project spikes\VTool.TechnicalSpike\VTool.TechnicalSpike.csproj --configuration Release
```

操作:

- 出力ウィンドウをダブルクリック: 設定画面を開く
- キャラクターをドラッグ: 移動
- マウスホイール: 拡大／縮小
- マイクへ話す: 明るさ、ジャンプ、口を切り替える

検証結果と未実施項目は[技術検証結果](../docs/architecture/technical-validation.md)を参照する。
