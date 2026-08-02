# vTool

vToolは、キャラクター画像をマイクなどの音声へ反応させ、口パクや簡単な動きとして表示するWindows向けデスクトップアプリです。

現在、このリポジトリでは旧版を全面刷新した`vTool v3.0.0`の設計を進めています。実装と正式な配布物はまだありません。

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

現在は要件・画面・技術方針を確定し、最小技術検証へ移る段階です。

次の技術検証では、キャラクター画面と設定画面の分離、PNG表示、マイク入力、音声連動、OBSキャプチャを確認します。

## ドキュメント

- [設計ドキュメント一覧](docs/README.md)
- [製品要件](docs/product-requirements.md)
- [技術スタックと配布構成](docs/architecture/technology-stack.md)
- [旧版から読み取った仕様](docs/legacy-specification.md)

画面モックアップは設計確認用であり、正式な製品画像や同梱素材ではありません。リポジトリをPublicへ変更する前に、外部素材とライセンスを再確認します。

## 旧版について

旧版のコードは設定移行と仕様確認に使用しますが、v3の公開ソースにはそのまま含めません。v3は旧版コードの移植ではなく、新しい技術構成で再実装します。

## ライセンス

vToolのソースコードとheconisが作成した関連文書は[MIT License](LICENSE)で公開します。

外部ライブラリと素材は[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)、公式版と派生版の表示方針は[TRADEMARKS.md](TRADEMARKS.md)を参照してください。

Copyright (c) 2026 heconis
