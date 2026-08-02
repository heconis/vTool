# 技術スタックと配布構成

状態: Accepted

版: 1.4

最終更新: 2026-08-02

## 1. 目的

Windows 11向けvToolを軽量かつ安定して動作させ、設定画面、キャラクター出力、Windows音声入力、インストール、更新を長期的に保守できる構成を定める。

## 2. 採用技術

| 領域 | 採用技術 | 方針 |
| --- | --- | --- |
| 言語 | C# | Windows APIとの連携と保守性を優先する |
| ランタイム | .NET 10 LTS | `win-x64`向け自己完結型として配布する |
| デスクトップUI | WPF | 設定画面とキャラクター出力を別のトップレベルウィンドウとして実装する |
| キャラクター描画 | Direct3D 11（Vortice.Windows） | 標準ウィンドウ枠を維持し、OBSゲームキャプチャへアルファを渡す |
| インストール・更新 | Velopack | ユーザー単位のインストールと利用者操作による更新を扱う |
| ソース管理 | 公開GitHubリポジトリ | ソースコード、Issue、リリース履歴を公開する |
| 更新配布元 | GitHub Releases | 安定版のインストーラーと更新パッケージを公開する |
| 主な利用者向け配布窓口 | BOOTH | 日本語の商品説明、無料版、支援版の配布窓口とする |
| コード署名 | SignPath Foundationを第一候補 | 公開ソースから生成した正式成果物へ署名する |
| ソースライセンス | MIT License | 利用、改造、再配布、商用利用を広く許可する |

Python製の旧版からコードを移植するのではなく、旧版仕様と設定移行要件を参照してC#で再実装する。

## 3. 配布形式

- 初期リリースの正式な配布形式は`vTool-Setup.exe`によるインストーラー版とする。
- インストールはユーザー単位とし、vTool自体の導入に管理者権限を要求しない構成を目標とする。
- .NETランタイムを同梱した自己完結型とし、利用者へ事前のランタイム導入を求めない。
- 利用者がダウンロード時に扱うファイルは原則として`vTool-Setup.exe`の1つとする。
- アプリ本体を無理に単一EXE化せず、インストール後の内部ファイル構成より起動速度と更新の安定性を優先する。
- ポータブル版は初期リリースの正式配布物に含めない。利用要望が確認できた場合に再検討する。
- ARM64版は初期リリースの正式配布物に含めず、`win-x64`版をWindows 11上で提供する。
- Windows 10で動作する可能性は妨げないが、正式な動作保証とテストの対象には含めない。
- 製品名は`vTool`を維持し、最初の正式安定版を`v3.0.0`とする。

## 4. GitHubとBOOTHの役割

### GitHub

- ソースコードをオープンソースとして公開する。
- GitタグとGitHub Releasesでバージョン履歴を管理する。
- GitHub Actionsでビルド、テスト、Velopackパッケージ生成、Release公開を自動化する。
- vToolの更新確認と更新パッケージ取得に使用する。
- GitHubから直接インストーラーを取得することも可能とする。

### BOOTH

- 一般利用者にとっての主な配布・紹介窓口とする。
- 無料版と支援版は機能、実行ファイル、更新経路を同一とする。
- BOOTHの商品説明でGitHubを主要導線として案内することを要件としない。
- BOOTHから導入した場合も、アプリ内更新はGitHub Releasesを配布元として使用する。
- BOOTH上の配布ファイル更新と、インストール済みアプリの更新処理は分離する。

## 5. リリース処理

安定版のリリースは次の流れを基本とする。

1. バージョンを更新し、Gitタグを作成する。
2. GitHub Actionsでビルドと自動テストを行う。
3. `win-x64`自己完結型のアプリを生成する。
4. Velopackでインストーラー、完全更新パッケージ、差分更新パッケージ、更新情報を生成する。
5. SignPathを導入済みの場合は、公開前に実行ファイルとインストーラーへ署名し、署名とタイムスタンプを検証する。
6. GitHub Releasesへ安定版として公開する。
7. BOOTHの無料版と支援版へ同じインストーラーを反映する。

初期リリースでは安定版チャンネルだけを提供し、プレリリースは通常利用者の更新確認対象に含めない。

## 6. アプリケーション境界

製品コードは次のプロジェクトへ分ける。依存方向と各層の責務の詳細は [アプリケーション構成](application-architecture.md) に従う。

| プロジェクト | 対象 | 主な責務 |
| --- | --- | --- |
| `VTool.Core` | `net10.0` | ドメインモデル、ユースケース、外部機能のインターフェース |
| `VTool.Infrastructure` | `net10.0-windows` | 保存、画像、音声、描画、更新、Windows連携の実装 |
| `VTool.App` | `net10.0-windows` | WPF画面、ViewModel、アプリケーションの構成 |
| `VTool.Core.Tests` | `net10.0` | Coreの単体テスト |
| `VTool.Infrastructure.Tests` | `net10.0-windows` | 保存形式やWindows連携境界のテスト |

技術検証プロジェクトは証拠として残すが、製品プロジェクトから参照しない。

論理的な責務は少なくとも次のように分離する。

実装では少なくとも次の責務を分離する。

| 領域 | 責務 |
| --- | --- |
| Core | 表情状態、音量判定、画像フォールバック、アニメーション状態 |
| Audio | マイク、PC全体、指定アプリの音声取得 |
| Rendering | キャラクターと背景の描画、直接操作 |
| Settings | 設定ウィンドウ、入力検証、自動保存 |
| Persistence | プロファイル、アプリ設定、旧版設定の読み取り |
| Update | GitHub Releasesの確認、ダウンロード、適用 |
| Platform | タスクトレイ、グローバルホットキー、Windows通知、ウィンドウ制御 |

更新処理や音声取得をUIへ直接埋め込まず、テスト時に代替実装へ差し替えられる境界を設ける。

## 7. 保存場所

- 利用者設定、プロファイル、移行状態はインストール先と分離して`%LocalAppData%\vTool`配下へ保存する。
- アプリ更新または再インストールで利用者設定を削除しない。
- アンインストール時に利用者設定を削除するかは、アンインストール設計時に別途決定する。

## 8. 実装前の技術検証

本実装へ入る前に、最小構成の試作で次を確認する。

- WPFの標準出力ウィンドウとDirect3D 11描画をOBSのウィンドウキャプチャとゲームキャプチャから安定して選択できること。
- 出力ウィンドウだけを取り込んだ場合に、設定画面とWindows通知が混入しないこと。
- 出力画面は黒く表示しながら、ゲームキャプチャの`透過を許可`で背景アルファが適用されること。
- 透過PNGの切り替え、明暗、ジャンプ、拡大縮小を行っても目標性能を満たせること。
- マイク入力から画像反映までの遅延が目標範囲に収まること。
- VelopackからGitHub Releases上のテスト版を確認し、更新後も設定を維持できること。

技術検証で重大な問題が見つかった場合は、WPFを含む描画方式だけを再評価し、製品要件を変更せずに解決できるかを先に検討する。

## 9. 関連

- [アプリケーション構成](application-architecture.md)
- [プロフィールと保存形式](profile-and-storage.md)
- [vTool v3実装計画](../development/implementation-plan.md)
- [技術検証結果](technical-validation.md)
- [製品要件](../product-requirements.md)
- [更新確認と手動アップデート](../design/update-flow.md)
- [コード署名とSmartScreen対応](code-signing.md)
- [オープンソースライセンス方針](licensing.md)
- [0014: C#・WPFとGitHub Releasesを採用する](../decisions/0014-windows-technology-and-distribution.md)
- [0020: 画面透過ではなくキャプチャ用アルファを使用する](../decisions/0020-capture-alpha-not-desktop-transparency.md)
- [0021: JSONプロフィールと管理下画像を採用する](../decisions/0021-json-profile-and-managed-assets.md)
- [.NETサポートポリシー](https://learn.microsoft.com/en-us/lifecycle/products/microsoft-net-and-net-core)
- [WPF概要](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/)
- [Velopack GitHub Actions](https://docs.velopack.io/distributing/github-actions)
