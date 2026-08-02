# 0019: MIT Licenseを採用する

状態: Accepted  
決定日: 2026-08-02

## 背景

新版vToolはソースコードを公開し、利用、改造、再配布を広く許可する。無料版と支援版に機能差を設けず、派生開発へ複雑な手続きを要求しないことを優先する。また、SignPath Foundationの無償コード署名へ申請するにはOSI承認のオープンソースライセンスが必要になる。

旧版の`legacy/LICENSE`にもMIT License本文とheconisの著作権表示があるが、新版ではプロジェクト本体、外部コンポーネント、名称・ロゴの扱いを明確に分ける。

## 決定

1. 新版vToolのソースコードとheconisが作成した関連文書をMIT Licenseで公開する。
2. 著作権表示を`Copyright (c) 2026 heconis`とする。
3. 外部ライブラリと第三者素材の条件を`THIRD_PARTY_NOTICES.md`で管理する。
4. 利用者が登録した画像へvToolのMIT Licenseを適用しない。
5. 出典と再配布条件を確認できない素材を正式配布物へ含めない。
6. vToolの名称と公式表示の誤認防止方針を`TRADEMARKS.md`で管理する。
7. 初期段階ではContributor License Agreementを必須にせず、コントリビューションもMIT Licenseで受け入れる。
8. 詳細な適用範囲と受け入れ条件は[オープンソースライセンス方針](../architecture/licensing.md)を正とする。

## 影響

- 第三者はvToolを商用利用し、改造版を販売できる。
- 派生版のソースコード公開は義務にならない。
- 再配布時には著作権表示とMIT License本文を残す必要がある。
- 正式リリース前に、依存関係と同梱素材のライセンス棚卸しが必要になる。
- SignPath申請時に、配布物がオープンソース条件を満たすことを説明しやすくなる。

## 関連

- [オープンソースライセンス方針](../architecture/licensing.md)
- [コード署名とSmartScreen対応](../architecture/code-signing.md)
- [製品要件](../product-requirements.md)
- [OSI: The MIT License](https://opensource.org/license/mit)
