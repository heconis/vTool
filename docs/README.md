# vTool 設計ドキュメント

最終更新: 2026-12-19

このディレクトリは、vTool の刷新に関する要件、現行仕様、設計上の意思決定を管理する。
実装より先に「何を作るか」と「なぜそうするか」を合意し、開発中の判断のぶれを防ぐことを目的とする。

## ドキュメント一覧

| ドキュメント | 内容 | 状態 |
| --- | --- | --- |
| [product-requirements.md](product-requirements.md) | 新しい vTool の目的、対象範囲、機能・品質要件 | Accepted |
| [legacy-specification.md](legacy-specification.md) | vTool v2.31 の実装から読み取った現行仕様 | Reviewed |
| [user-guide.md](user-guide.md) | インストール、初回設定、OBS、表情、音声、更新の利用者向け手順 | Ready |
| [user-flows/first-run-setup.md](user-flows/first-run-setup.md) | 初回セットアップの画面、分岐、文言、エラー | Accepted |
| [design/first-run-setup.md](design/first-run-setup.md) | 初回セットアップのビジュアル基準と画面構成 | Accepted |
| [design/settings-window.md](design/settings-window.md) | 通常設定ウィンドウの情報設計と画面構成 | Accepted |
| [design/task-tray-menu.md](design/task-tray-menu.md) | 設定表示と終了だけのタスクトレイメニュー | Accepted |
| [design/character-output-window.md](design/character-output-window.md) | OBS用キャラクター出力と直接操作 | Accepted |
| [design/image-fallback-rules.md](design/image-fallback-rules.md) | 口パク・まばたき画像が不足した場合の決定表 | Accepted |
| [design/update-flow.md](design/update-flow.md) | 起動時の更新確認と利用者操作による更新 | Accepted |
| [architecture/technology-stack.md](architecture/technology-stack.md) | C#・WPF、配布、GitHub Releasesの技術構成 | Accepted |
| [architecture/technical-validation.md](architecture/technical-validation.md) | WPF、音声、性能、Velopackの試作結果と残検証 | Accepted |
| [architecture/application-architecture.md](architecture/application-architecture.md) | 製品プロジェクト、依存方向、実行時の責務 | Accepted |
| [architecture/profile-and-storage.md](architecture/profile-and-storage.md) | JSONプロフィール、画像管理、旧版データ変換 | Accepted |
| [architecture/code-signing.md](architecture/code-signing.md) | コード署名、SmartScreen、SignPath申請方針 | Accepted |
| [architecture/licensing.md](architecture/licensing.md) | MIT License、外部素材、名称・ロゴの扱い | Accepted |
| [development/implementation-plan.md](development/implementation-plan.md) | 実装順序、品質条件、次のPRの範囲 | Accepted |
| [development/quality-improvement-plan.md](development/quality-improvement-plan.md) | v3.0.0 公開後の品質改善方針、各段階の完了条件と進捗 | Planned |
| [development/release-process.md](development/release-process.md) | インストーラー、更新、未署名リリース、将来の署名導入手順 | Implemented |
| [development/beta-test-plan.md](development/beta-test-plan.md) | Windows 11実機テスト、公開阻止条件、ベータ公開判定 | Completed |
| [development/signpath-application.md](development/signpath-application.md) | SignPath Foundation初回申請の結果と再申請条件 | Not accepted |
| [distribution/booth-listing-v3.md](distribution/booth-listing-v3.md) | v3正式版のBOOTH商品名、説明文、掲載時チェック | Ready |
| [distribution/release-announcement-v3.md](distribution/release-announcement-v3.md) | v3正式公開時のX告知文、画像、投稿順 | Ready |
| [releases/3.0.0.md](releases/3.0.0.md) | v3.0.0正式版のGitHub Release向け説明 | Ready |
| [decisions/0001-product-direction.md](decisions/0001-product-direction.md) | 初期の製品方針と確定事項 | Accepted |
| [decisions/0002-expression-and-audio-input.md](decisions/0002-expression-and-audio-input.md) | 表情数とPC音入力の方針 | Accepted |
| [decisions/0003-settings-entry.md](decisions/0003-settings-entry.md) | 設定画面を開く方法 | Accepted |
| [decisions/0004-progressive-onboarding.md](decisions/0004-progressive-onboarding.md) | 1画像から始める段階的セットアップ | Accepted |
| [decisions/0005-first-run-flow.md](decisions/0005-first-run-flow.md) | 初回セットアップの分岐と完了条件 | Accepted |
| [decisions/0006-onboarding-visual-direction.md](decisions/0006-onboarding-visual-direction.md) | 初回セットアップのビジュアル方針 | Accepted |
| [decisions/0007-background-display-and-direct-manipulation.md](decisions/0007-background-display-and-direct-manipulation.md) | 背景・表示の独立画面と出力上の直接操作 | Accepted |
| [decisions/0008-expression-hotkey-defaults.md](decisions/0008-expression-hotkey-defaults.md) | 表情追加時のホットキー自動割り当て | Accepted |
| [decisions/0009-minimal-task-tray-menu.md](decisions/0009-minimal-task-tray-menu.md) | タスクトレイメニューの最小化 | Accepted |
| [decisions/0010-disable-output-minimize.md](decisions/0010-disable-output-minimize.md) | キャラクター画面の最小化無効化 | Accepted |
| [decisions/0011-no-click-through.md](decisions/0011-no-click-through.md) | クリック透過機能の非採用 | Accepted |
| [decisions/0012-no-always-on-top-initially.md](decisions/0012-no-always-on-top-initially.md) | 常時最前面機能を初期リリースから除外 | Accepted |
| [decisions/0013-image-fallback-priority.md](decisions/0013-image-fallback-priority.md) | 任意画像のフォールバック優先順位 | Accepted |
| [decisions/0014-windows-technology-and-distribution.md](decisions/0014-windows-technology-and-distribution.md) | C#・WPFとGitHub Releasesの採用 | Accepted |
| [decisions/0015-user-initiated-update.md](decisions/0015-user-initiated-update.md) | 起動時に確認し利用者操作で更新 | Accepted |
| [decisions/0016-windows-10-unsupported.md](decisions/0016-windows-10-unsupported.md) | Windows 10を正式サポートしない | Accepted |
| [decisions/0017-product-name-and-version-3.md](decisions/0017-product-name-and-version-3.md) | 製品名vToolを維持しv3へ移行 | Accepted |
| [decisions/0018-code-signing-and-smartscreen.md](decisions/0018-code-signing-and-smartscreen.md) | SignPathを第一候補とするコード署名方針 | Accepted |
| [decisions/0019-mit-license.md](decisions/0019-mit-license.md) | 新版vToolへMIT Licenseを採用 | Accepted |
| [decisions/0020-capture-alpha-not-desktop-transparency.md](decisions/0020-capture-alpha-not-desktop-transparency.md) | 画面透過ではなくOBSキャプチャ用アルファを使用 | Accepted |
| [decisions/0021-json-profile-and-managed-assets.md](decisions/0021-json-profile-and-managed-assets.md) | JSONプロフィールと管理下画像の採用 | Accepted |

## 状態の定義

- `Draft`: 検討中。内容は変更される。
- `Proposed`: 合意待ち。
- `Accepted`: 採用済み。変更時は理由を意思決定ログへ残す。
- `Implemented`: 実装と検証が完了している。
- `Ready`: 内容が確定し、公開または外部作業へ使用できる。
- `Superseded`: 別の文書または決定で置き換えられた。

## 運用ルール

1. 要望は、まず `product-requirements.md` の要件または未決事項として記録する。
2. 技術や画面構成に影響する決定は `decisions` に理由とともに残す。
3. 要件には可能な限り受け入れ条件を付け、実装完了を判定できるようにする。
4. 競合製品の機能数を追わず、vTool の中心価値である「簡単に使い始められること」を優先する。
5. 実装固有の詳細は要件書へ混ぜず、アーキテクチャ設計・UI設計へ分離する。

## 今後追加する文書

- 通常設定のユーザーフロー
- 旧版移行のテストマトリクス
