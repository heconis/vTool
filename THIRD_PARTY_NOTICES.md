# Third-party notices

最終更新: 2026-08-09

vToolはMIT Licenseで公開する。ただし、外部ライブラリ、フォント、画像、アイコンなど、第三者が権利を持つ要素にはそれぞれのライセンスと利用条件が適用される。

## vTool v3製品版に含まれるコンポーネント

依存関係はNuGetのロック結果を基準とする。同じプロジェクトから分割提供されているパッケージは1行へまとめている。

| コンポーネント | バージョン | 用途 | ライセンス | ソース |
| --- | --- | --- | --- | --- |
| .NET Windows Desktop Runtime | 10.0系列 | 自己完結型アプリ実行環境 | MITほか | <https://github.com/dotnet/runtime> |
| Microsoft.Data.Sqlite / Core | 10.0.10 | 旧版SQLite設定の読み取り | MIT | <https://github.com/dotnet/efcore> |
| NAudio（Core、Wasapi、WinMM、WinForms、Midi、Asioを含む） | 2.3.0 | マイク・PC音声入力 | MIT | <https://github.com/naudio/NAudio> |
| SQLitePCLRaw（bundle、core、provider） | 2.1.11 | SQLiteネイティブ連携 | Apache-2.0 | <https://github.com/ericsink/SQLitePCL.raw> |
| SQLitePCLRaw.lib.e_sqlite3 | 2.1.12 | SQLiteネイティブライブラリ | Apache-2.0 | <https://github.com/ericsink/SQLitePCL.raw> |
| Velopack | 1.2.0 | インストールとアップデート | MIT | <https://github.com/velopack/velopack> |
| Vortice.Windows（DirectX、DXGI、D3DCompiler、Direct3D11を含む） | 3.8.3 | Direct3D 11描画 | MIT | <https://github.com/amerkoleci/Vortice.Windows> |
| Vortice.Mathematics | 2.1.0 | 描画用数値型 | MIT | <https://github.com/amerkoleci/Vortice.Mathematics> |
| SharpGen.Runtime / COM | 2.4.2-beta | DirectX COM相互運用 | MIT | <https://github.com/SharpGenTools/SharpGenTools> |

各コンポーネントの著作権は、それぞれの著作権者およびコントリビューターに帰属する。ライセンス本文と著作権表示はリンク先のリポジトリおよび配布パッケージを正とする。

外部コンポーネントを追加・更新する際は、MIT LicenseのvToolから利用・再配布できること、通知内容、SignPath Foundationのオープンソース署名条件を再確認する。

## 画像・フォント・その他の素材

- vToolのアプリアイコンはheconisが管理するプロジェクト固有の素材であり、第三者素材ではない。リポジトリと配布物に含まれる著作物としてMIT Licenseを適用し、公式版との誤認を避ける表示については`TRADEMARKS.md`を適用する。
- 利用者がvToolへ登録した画像の権利は、各利用者と素材の権利者に帰属する。
- vToolのMIT Licenseは、利用者が登録した画像へ適用されない。
- 第三者素材をvTool本体へ同梱する場合は、再配布と改変を許可する根拠をこの文書へ記録する。
- 出典または再配布条件が確認できない素材は、正式な配布物へ含めない。
- `docs/design/mockups`内の画像は設計確認用であり、そのまま製品へ同梱するランタイム素材ではない。

## 旧版コード

`legacy`ディレクトリは旧vToolの仕様確認と設定移行のためにローカルだけへ保存している。旧版に含まれるコードと外部コンポーネントについては、旧版に付属する`LICENSE`および各コンポーネントの利用条件も参照すること。

## リリース前チェック

- 依存関係一覧とロックファイルが一致している。
- vToolの`LICENSE.txt`、`THIRD_PARTY_NOTICES.txt`、`PRIVACY.txt`をインストーラーへ同梱している。
- BOOTH版とGitHub Releases版へ同じ通知ファイルを含めている。
- 同梱画像、フォント、アイコンの出典と再配布条件を確認している。
- 削除済み依存関係の不要な通知を整理している。
