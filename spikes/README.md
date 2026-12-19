# Technical spikes

このディレクトリには、本実装へ入る前に技術的な成立性とリスクを確認するための破棄可能な試作を置く。

## VTool.OutputProbe — 製品版出力の性能計測

Windows のデスクトップで実行する。製品の出力ウィンドウと描画・保存処理を使うが、設定・画像はテスト専用一時フォルダに作成する。マイク、配信、録画、更新処理は起動しない。比較中は画面を閉じたりサイズを変えたりせず、同じ DPI、リフレッシュレート、電源設定を使う。

```powershell
dotnet build spikes/VTool.OutputProbe -c Release
./spikes/VTool.OutputProbe/Measure-Output.ps1 -Seconds 10 -Rounds 2 |
    Format-Table mode, presents, previews, cpuPercent, gpu3DPercent, privateMiB, allocatedKiBps, responses, p95Ms
```

- 8秒の起動待ち後、静止、呼吸、合成発話、表情切替の順に各区間の直前に1秒待って測定する。1周は約44秒（各10秒の場合）。同じプロセスで繰り返す。長時間試験の例は `-Seconds 60 -Rounds 15`（約1時間）。
- 合成入力は20 ms周期。発話は240 msごとに60 msだけ音量0.18、表情切替は500 msごと。口と表情には同じ1024角のロゴを異なるIDで取り込み、別テクスチャへの交換を測る。画像の見た目で口の開閉を判別する試験ではない。
- OBS併用時は「ゲームキャプチャ」で特定のウィンドウを選び、実行ファイル名 `VTool.OutputProbe.exe` を照合する。計測開始前にOBSログで共有テクスチャの取得成功を確認する。計測スクリプト自体はOBSを操作しない。
- 出力先は実行ごとに表示される。行単位のJSONの前にPID等のヘッダーがある。CPUは全論理コアで正規化。GPUはWindowsの対象PIDの3Dエンジン使用率の合計を1秒ごとに取得し、区間内の平均を表示する。カウンターを取得できない場合は欠測であり、0%ではない。
- `callbacks` はWPF描画イベント数、`presents` はDirect3Dの提示回数。発話での `p95Ms` は合成音量の通知直前から、口画像切替後の最初の Present 呼び出し完了まで。音声機器・バッファ・実画面やOBSでの表示までの遅延は含まない。`responses` と `onsets` を併記し、未反映の発話がないか確認する。
- `allocatedKiBps` は計測処理を含むプロセス全体でのマネージド割当速度。使用中のメモリ量と混同しない。初回の画像デコードやJITの影響を区別するため、周回別の値も確認する。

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
