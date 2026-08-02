# vTool v3 技術検証結果

状態: Draft

版: 0.4

最終更新: 2026-08-02

## 1. 結論

C#、.NET 10、WPF、Direct3D 11、NAudio、Velopackの構成は、vTool v3の本実装へ進む候補として採用を継続する。

検証用PCでは、Windows標準フレームを持つ不透明ウィンドウと、OBSゲームキャプチャ向けのアルファ付きDirect3D描画を両立できた。GPUから描画結果を読み戻し、背景アルファが`0`、キャラクター部分が`255`であることも確認した。利用者による実機確認でも、OBSゲームキャプチャの`透過を許可`を有効にすると背景が正しく透明になった。マイク・PC全体音声、独立設定画面、自己完結版、Velopackパッケージの生成も成立している。

音声バッファ時間を含むソフトウェア経路の推定遅延は、3回の計測すべてでp95が`30.80～31.09 ms`となり、50 ms目標を満たした。音源、入力機器、ディスプレイを含む物理的な往復測定、OBSウィンドウキャプチャの詳細確認、GitHub Releasesを介した更新と設定維持は未検証である。判定は`条件付きGo`とする。

## 2. 検証環境

| 項目 | 値 |
| --- | --- |
| OS | Windows 11 Insider系ビルド 10.0.26200、64-bit |
| SDK／ランタイム | .NET SDK 10.0.100／.NET 10.0.0 |
| GPU | NVIDIA GeForce RTX 5070 Ti |
| 描画 | Direct3D 11、`B8G8R8A8_UNorm`、DXGI `AlphaMode.Ignore` |
| 音声 | RME Babyface Proを既定通信入力として使用 |
| OBS | 利用者環境でゲームキャプチャと`透過を許可`を手動確認。バージョン未記録 |

数値は5秒程度の短時間測定であり、製品版の長時間安定性を保証するものではない。

## 3. 試作の範囲

`spikes/VTool.TechnicalSpike`に次を実装した。

- 標準タイトルバー、リサイズ、最大化、閉じるを持ち、最小化を無効にした出力ウィンドウ
- Direct3D 11フリップモデルのスワップチェーンとアルファ付き描画
- 出力とは別のトップレベルウィンドウとして開く設定画面
- 音声反応、ドラッグ移動、ホイール拡大縮小、ダブルクリック
- WASAPIによる既定マイク入力とPC全体のループバック取得
- Velopackの起動フック、自己完結publish、更新パッケージ生成
- GitHub Releasesの更新確認、利用者操作によるダウンロード・適用・再起動
- `%LocalAppData%\vTool`に保存する更新テスト値と起動回数
- GPU描画面のアルファ読み戻しと音声からGPU提示までの遅延統計を含むJSON自動診断

## 4. 結果

| 検証項目 | 結果 | 判定 |
| --- | --- | --- |
| .NET 10ビルド | 警告0、エラー0 | Pass |
| 標準ウィンドウ枠 | `SingleBorderWindow`、`AllowsTransparency=false` | Pass |
| 最小化無効 | Win32スタイルから最小化ボタンを無効化 | Pass |
| Direct3D 11描画 | RTX 5070 Tiで初期化、描画エラーなし | Pass |
| キャプチャ用アルファ | 背景`0`、キャラクター`255`をGPUから読み戻し | Pass |
| キャラクター形状 | 不透明領域310×565 px、縦横比0.549、画面占有率49.7%×83.0% | Pass |
| 描画 | 約67.6 fps（画面更新イベントに同期） | Pass |
| CPU | 正規化平均約2.8% | Pass |
| 起動 | プロセス開始からWindow Loadedまで約663 ms | Pass |
| メモリ | 診断処理を含むWorking Set約178 MiB | 記録値、基準未確定 |
| マイク | 5秒台で438コールバック、エラーなし | Pass |
| 音声バッファ | 3回で各316～320サンプル、p95はいずれも`20.00 ms` | Pass |
| コールバック→GPU提示 | 3回のp95が`10.80～11.09 ms` | Pass |
| 推定入力→GPU提示 | バッファp95＋処理p95＝`30.80～31.09 ms` | Pass、50 ms目標以内 |
| PC全体音声 | 1秒で19コールバック、376,320 byte、エラーなし | Pass |
| 指定アプリ音声 | 安定版NAudio 2.3.0に公開APIなし | 実装方式の追加検証待ち |
| Velopack | 起動フック、publish、成果物生成 | Pass |
| OBSゲームキャプチャ | `透過を許可`で背景透過を利用者が手動確認 | Pass |
| OBSウィンドウキャプチャ | 単色背景での詳細確認は未実施 | Pending |
| GitHub Releases更新 | 手動更新UIと設定維持用状態を実装。プレリリース公開前 | In progress |

## 5. 透過方式の判断

WPFの`AllowsTransparency=true`はデスクトップ上のウィンドウ自体を透明にする方式で、標準ウィンドウ枠を使用できない。これは旧vToolの「画面上は黒、OBSでは透明」という挙動と異なるため採用しない。

試作では、WPFは通常のトップレベルウィンドウとして標準フレームと入力を担当し、同じクライアント領域へDirect3D 11で描画する。DXGIの`AlphaMode.Ignore`によりデスクトップ合成ではアルファを無視してRGBの黒を表示し、描画テクスチャ自体には背景`A=0`を保持する。OBSゲームキャプチャがDirect3Dの描画面を取得し`透過を許可`を適用する構成を狙う。

GPU読み戻しによるアルファ保持の自動確認と、OBSゲームキャプチャによる実際の透過を確認済みである。初回確認時に仮キャラクターが横へ伸びた問題は、動的な定数バッファへ不適切な更新方法を使用し、倍率と縦横比がGPUへ渡っていなかったことが原因だった。`MapMode.WriteDiscard`による更新へ修正し、不透明領域の寸法と縦横比も自動診断へ追加した。

## 6. 残りの実機検証

### OBS

ゲームキャプチャで背景が透明になる基本経路は確認済みである。今後は次を追加確認する。

1. 輪郭の半透明ピクセルが暗く縁取られず正しく合成されること。
2. 設定画面を開いてもキャプチャへ混入しないこと。
3. リサイズ、最大化、画像切り替え、vTool再起動後の再取得が安定すること。
4. 単色背景ではウィンドウキャプチャとゲームキャプチャの双方が安定すること。

### 音声遅延

自動診断では、各WASAPIコールバックが含む音声バッファ時間と、そのコールバック時刻から音量値を使ったフレームの`Present`完了までを記録する。別々に求めたp95を加算した値を、ソフトウェア経路の保守的な推定値とした。3回の計測結果は`31.09 ms`、`30.80 ms`、`30.93 ms`だった。30サンプル以上かつ推定p95が50 ms以下の場合だけ自動判定をPassとする。

この値には、マイクやオーディオインターフェース内部のA/D変換、ドライバーがWASAPIへ渡すまでの待ち、ディスプレイの表示遅延は含まれない。公開前に次の物理測定を追加する。

1. 120 fps以上、可能なら240 fpsのカメラへ、手をたたく位置とvToolの口が同時に写るようにする。
2. 静かな環境で10回以上手をたたき、手が接触したフレームから口の表示が変化した最初のフレームまでを数える。
3. `フレーム数÷撮影fps×1000`で各回の遅延msを求める。
4. 外れ値を残したままp95を算出し、50 ms以下を目標とする。240 fpsでは1フレーム約4.17 msの分解能となる。
5. 50 msを超える場合は、WASAPIバッファ、音量平滑化、描画タイミングを個別に計測して原因を切り分ける。

### 更新と設定維持

テスト用プレリリースで旧版と新版を作り、利用者操作による更新、再起動、`%LocalAppData%\vTool`の設定維持、更新失敗時の旧版継続を確認する。試作では更新を自動適用せず、設定画面の`更新を確認`と`ダウンロードして更新`を分離した。

リポジトリが非公開の検証期間だけ、GitHub API用トークンを`VTOOL_UPDATE_TEST_TOKEN`環境変数から受け取る。トークンは実行ファイル、状態ファイル、診断JSONへ保存しない。リポジトリ公開後の製品版は認証なしの`GithubSource`を使用する。

## 7. 再現方法

```powershell
dotnet tool restore
dotnet test vTool.sln --configuration Release
dotnet run --project spikes\VTool.TechnicalSpike\VTool.TechnicalSpike.csproj --configuration Release
```

自動診断:

```powershell
dotnet run --project spikes\VTool.TechnicalSpike\VTool.TechnicalSpike.csproj --configuration Release -- --diagnostics artifacts\technical-validation-latency.json
```

## 8. 参考

- [OBS Game Capture](https://obsproject.com/kb/game-capture-source)
- [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows)
- [NAudio](https://github.com/naudio/NAudio)
- [Velopack](https://github.com/velopack/velopack)
- [0020: 画面透過ではなくキャプチャ用アルファを使用する](../decisions/0020-capture-alpha-not-desktop-transparency.md)
- [技術スタックと配布方針](technology-stack.md)
- [製品要件](../product-requirements.md)
