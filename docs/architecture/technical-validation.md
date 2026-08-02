# vTool v3 技術検証結果

状態: Draft

版: 0.1

最終更新: 2026-08-02

## 1. 結論

C#、.NET 10、WPF、NAudio、Velopackの構成は、vTool v3の本実装へ進める基盤として採用を継続する。

検証用PCでは、透過PNG相当の描画、音声連動、設定画面の分離、自己完結版の生成、Velopackパッケージ生成が成立した。CPU使用率と起動時間の候補値も満たした。

ただし、OBSでの実キャプチャ、音がマイクへ入ってから画面へ現れるまでの物理的な往復測定、GitHub Releasesを介した更新と設定維持は未検証である。また、指定アプリ単位の音声取得は安定版NAudio 2.3.0だけでは直接実装できないため、独立した追加検証が必要である。

判定は`条件付きGo`とする。WPFを変更する理由は現時点ではない。

## 2. 検証環境

| 項目 | 値 |
| --- | --- |
| OS | Windows 11 Insider系ビルド 10.0.26200、64-bit |
| SDK／ランタイム | .NET SDK 10.0.100／.NET 10.0.0 |
| 描画 | WPF Render Tier 2 |
| 音声 | RME Babyface Proを既定通信入力として使用 |
| 入力デバイス | WASAPIで20入力エンドポイントを検出 |
| OBS | 検証用PCにインストールを確認できず、未実施 |

数値は検証用PCでの5秒間の短時間測定であり、製品版の長時間安定性を保証するものではない。

## 3. 試作の範囲

`spikes/VTool.TechnicalSpike`に次を実装した。

- 安定したタイトル`vTool Character Output`を持つ、背景透過のWPF出力ウィンドウ
- 出力とは別のトップレベルウィンドウとして開く設定画面
- アルファ付きPNGのメモリ内エンコード・デコードと、口開閉画像の切り替え
- 明暗、ジャンプ、ドラッグ移動、ホイール拡大縮小
- WASAPIによる既定マイク入力と音量ピーク計算
- WASAPIループバックによるPC全体の再生音取得
- Velopackの起動フック、自己完結publish、フル／差分更新パッケージ生成
- JSON形式の自動診断と音声ピーク計算の自動テスト

このコードは技術的な成立性を確認するための試作であり、製品版の画面設計やアーキテクチャをそのまま確定するものではない。

## 4. 結果

| 検証項目 | 結果 | 判定 |
| --- | --- | --- |
| .NET 10 WPFのビルド | 警告0、エラー0 | Pass |
| 透過出力 | `AllowsTransparency=true`、アルファPNGは`Bgra32`でデコード | Pass |
| 設定画面の分離 | 出力と所有関係を持たない別トップレベルウィンドウとして同時表示 | Pass |
| 描画 | 約91.2描画イベント/秒 | Pass |
| CPU | 診断実行中の正規化平均約2.9% | Pass、5%候補値以内 |
| 起動 | プロセス開始から出力Window Loadedまで約608 ms | Pass、2秒候補値以内 |
| メモリ | 設定画面と診断処理を含むWorking Set約163 MiB | 記録、基準未確定 |
| マイク | 5.6秒で437コールバック、エラーなし | Pass |
| 音声コールバック→UI | 最終観測値約0.21 ms、WASAPIバッファ設定20 ms | Partial、物理的往復測定が必要 |
| PC全体音声 | 1秒で19コールバック、372,480 byte、エラーなし | Pass |
| 指定アプリ音声 | 安定版NAudio 2.3.0に公開APIなし | Blocked for implementation choice |
| Velopack SDK | 1.2.0起動フックをエントリーポイントで検証 | Pass |
| 自己完結配布 | `win-x64`のpublish成功 | Pass |
| Velopack成果物 | Setup EXE、Portable ZIP、full／delta nupkgを生成 | Pass |
| OBSウィンドウキャプチャ | OBS未導入のため未実施 | Pending |
| OBSゲームキャプチャ | OBS未導入のため未実施 | Pending、高リスク |
| GitHub Releases更新 | 公開テストリリースを作らないため未実施 | Pending |
| 更新後の設定維持 | インストールと更新を実行していないため未実施 | Pending |

Velopackの0.1.0から0.1.1への試作差分パッケージは約0.16 MiB、fullパッケージは約74.74 MiB、自己完結Setup EXEは約78.99 MiBだった。成果物は`artifacts/`配下へ生成し、Gitには含めない。

## 5. 判明した制約

### 5.1 透過WPFウィンドウ

WPFでクライアント領域を透過する場合、`AllowsTransparency=true`には`WindowStyle=None`が必要となる。そのため、製品版ではタイトルバー、リサイズ、最大化、閉じる操作を必要な範囲で独自実装する。最小化を提供しない方針とは整合する。

透過ウィンドウは通常の不透明WPFウィンドウより描画負荷が高くなり得る。今回の短時間測定は候補値内だが、複数解像度、複数DPI、長時間動作でも再測定する。

### 5.2 指定アプリの音声取得

安定版NAudio 2.3.0ではマイクとPC全体のループバック取得は成立したが、プロセス単位ループバックの公開APIは確認できなかった。NAudio 3は2026-08-02時点でプレビュー版であり、製品依存には採用しない。

本実装では`IAudioLevelSource`相当の境界を設け、マイクとPC全体を安定版で先行実装する。指定アプリ入力は、次のいずれかを決める追加スパイクまでUIを完成扱いにしない。

1. WindowsのProcess Loopback APIを薄い独自実装で呼び出す。
2. NAudio 3の正式版を待って再評価する。
3. v3.0.0だけ対象外とし、後続版へ移す。

### 5.3 更新

Velopackによるローカルパッケージ生成と差分生成は成立した。GitHub Releases上の更新検出には公開リポジトリまたは認証情報が必要となる。一般利用者へ認証情報を配布しないため、正式な更新試験はリポジトリを公開できる状態にした後で行う。

## 6. 残りの実機検証

### OBS

1. 試作を起動し、OBSのウィンドウキャプチャで`vTool Character Output`を選ぶ。
2. 設定画面を開閉し、キャプチャへ混入しないことを確認する。
3. 透過背景、単色背景、ウィンドウリサイズ、最大化、画像切り替えを確認する。
4. vToolを再起動し、OBSが同じ出力を再取得できることを確認する。
5. ゲームキャプチャでも同じ項目を確認する。取得できない場合は、WPF描画方式を変更する前にウィンドウキャプチャを正式推奨へ限定できるか判断する。

### 音声遅延

音声信号と画面変化を同一の高フレームレート動画または計測機器で記録し、マイク入力開始から画像変化までを測る。WASAPIの20 msバッファとUIディスパッチだけでは50 ms目標内が見込めるが、今回の0.21 msは音声データ受領後だけの値なので、NFR-PERF-001の達成値には使用しない。

### 更新と設定維持

公開前のテスト用リリースで旧版と新版を作り、利用者操作による更新、再起動、`%LocalAppData%\vTool`の設定維持、更新失敗時の旧版継続を確認する。インストールやリリース作成はPCとGitHubの状態を変更するため、別作業として実施する。

## 7. 再現方法

```powershell
dotnet tool restore
dotnet test vTool.sln --configuration Release
dotnet run --project spikes\VTool.TechnicalSpike\VTool.TechnicalSpike.csproj --configuration Release
```

自動診断は次で実行する。

```powershell
dotnet run --project spikes\VTool.TechnicalSpike\VTool.TechnicalSpike.csproj --configuration Release -- --diagnostics artifacts\technical-validation.json
```

Velopack成果物は次で再生成できる。

```powershell
dotnet publish spikes\VTool.TechnicalSpike\VTool.TechnicalSpike.csproj --configuration Release --runtime win-x64 --self-contained true --output artifacts\publish
dotnet tool run vpk pack --packId heconis.vTool.TechnicalSpike --packVersion 0.1.0 --packDir artifacts\publish --mainExe vTool.TechnicalSpike.exe --outputDir artifacts\Releases
```

## 8. 参照

- [WPF Window.AllowsTransparency](https://learn.microsoft.com/dotnet/api/system.windows.window.allowstransparency)
- [NAudio](https://github.com/naudio/NAudio)
- [NAudio: WASAPI loopback capture](https://github.com/naudio/NAudio/blob/master/Docs/WasapiLoopbackCapture.md)
- [Velopack: WPF getting started](https://docs.velopack.io/getting-started/wpf)
- [Velopack: GitHubによるセルフホスト](https://docs.velopack.io/distributing/self-hosting)
- [技術スタックと配布構成](technology-stack.md)
- [製品要件](../product-requirements.md)
