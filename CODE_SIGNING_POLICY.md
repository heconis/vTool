# Code signing policy

最終更新: 2026-08-09

vToolの正式なWindows向け配布物は、公開リポジトリのソースコードとビルド手順からGitHub Actionsで生成します。署名導入後は、同じ検証済み成果物をGitHub ReleasesとBOOTHへ公開します。

Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

## 役割

- Authors: [heconis](https://github.com/heconis)
- Reviewers: [heconis](https://github.com/heconis)
- Approvers: [heconis](https://github.com/heconis)

個人開発のため現時点では同一人物が各役割を担当します。外部からの変更はPull Requestで内容を確認してから取り込み、署名要求はリリース内容を再確認して手動で承認します。

## 署名対象と経路

- vTool自身の公開ソースから生成されるWindows実行ファイルとインストーラーだけを対象とします。
- GitHubホストランナー上でテストとビルドを行い、GitHub Actionsの成果物をSignPathへ提出します。
- 署名済みファイルの製品名、バージョン、署名、タイムスタンプを検証します。
- 署名後の成果物を変更せず、SHA-256チェックサムとともに公開します。
- 署名要求ごとにApproverの手動承認を必要とします。

SignPathの承認前に公開するベータ版は未署名であることを明記し、同じビルドで生成したSHA-256チェックサムを提供します。公開配布に自己署名証明書は使用しません。

## プライバシー

vToolが行う通信と保存内容は[プライバシーポリシー](PRIVACY.md)を参照してください。vToolは、起動時にアップデートを確認する場合、または利用者がアップデートを開始した場合を除き、情報を外部のネットワークシステムへ送信しません。

## SignPath Foundationに関する免責

SignPath Foundation cannot acccept any liability for damages resulting from software signed with certificates that were issued to SignPath Foundation and provided to Open Source projects.
