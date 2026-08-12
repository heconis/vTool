# 0018: SignPath Foundationを第一候補としてコード署名する

状態: Accepted  
決定日: 2026-08-02

## 背景

BOOTHやGitHub Releasesからダウンロードした未署名のEXEは、Microsoft Defender SmartScreenから発行元不明として強い警告を受けやすい。自己署名証明書も一般利用者のWindowsでは信頼されず、公開配布の改善にならない。

vToolはソースと実行ファイルをオープンソースとして公開するため、SignPath Foundationの無償コード署名へ申請できる可能性がある。一方、申請には公開実績、OSI承認ライセンス、検証可能なビルド、プロジェクト運用方針などの条件がある。

## 決定

1. 正式版の第一候補としてSignPath Foundationのオープンソース向け署名を申請する。
2. 署名用ビルドをGitHub Actions上の公開ソースから再現可能な経路に限定する。
3. SignPath署名時の発行元が`SignPath Foundation`になることを受け入れる。
4. 申請前のテスト版は未署名で配布できるが、SmartScreen案内とSHA-256チェックサムを掲載する。
5. 公開配布に自己署名証明書を使用しない。
6. SignPathを利用できない場合はOVコード署名証明書、Microsoft Store、未署名継続の順に費用と利用状況を踏まえて再検討する。
7. EV証明書をSmartScreen回避だけの目的で採用しない。
8. 詳細な準備、署名工程、受け入れ条件は[コード署名とSmartScreen対応](../architecture/code-signing.md)を正とする。

## 影響

- オープンソースライセンス、プライバシーポリシー、コード署名ポリシーを公開前に用意する必要がある。
- リポジトリ関係者の多要素認証と、署名承認者の役割が必要になる。
- 署名導入後も、公開直後にはSmartScreen警告が表示される可能性がある。
- 署名済みファイルを変更せず、BOOTHとGitHub Releasesへ同一成果物を公開する必要がある。

## 2026-08-13追記

SignPath Foundationの初回申請は、公開認知度のシグナルが現時点では不足しているとして採用されなかった。決定6の代替方針に従い、利用状況と費用が見合うまでは未署名配布を継続する。v3.0.0は未署名の正式版として公開し、SmartScreenの案内とSHA-256チェックサムを提供する。公開実績と外部で確認できる認知を蓄積した後に再申請を検討する。

## 関連

- [コード署名とSmartScreen対応](../architecture/code-signing.md)
- [技術スタックと配布構成](../architecture/technology-stack.md)
- [製品要件](../product-requirements.md)
- [Microsoft: SmartScreen reputation](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)
- [SignPath FoundationのOSS条件](https://signpath.org/terms.html)
