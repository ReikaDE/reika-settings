# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# Settings > Users.

users-you = 自分のアカウント
users-picture = 画像
users-picture-change = 画像を変更…
users-picture-remove = 画像を削除
users-picture-choose = 画像を選択
users-picture-files = 画像
users-picture-unreadable = このファイルは画像として読み込めません。PNG または JPEG ファイルをお試しください。
users-name = 名前
users-name-save = 保存
users-name-hint = ランチャーとロック画面に表示されます。サインインに使うユーザー名は変わりません。
users-type = アカウントの種類
users-type-administrator = 管理者
users-type-standard = 標準
users-password = パスワード
users-password-change = パスワードを変更…
users-not-allowed = 変更されませんでした: このアカウントでは変更できません。
users-failed = 変更できませんでした。
users-no-service = このコンピューターのユーザー情報にアクセスできません。accountsservice パッケージがない可能性があります。

## Changing your password

users-password-title = パスワードの変更
users-password-present = 現在のパスワード
users-password-new = 新しいパスワード
users-password-again = 新しいパスワード (確認)
users-password-wallet-hint = サインイン時に開くウォレットのパスワードは、ウォレット側でも変更するまで古いままです。
users-password-caps-lock = Caps Lock がオンです。
users-password-differ = 新しいパスワードが一致しません。確認用をもう一度入力してください。
users-password-wrong = 現在のパスワードが違います。
users-password-refused = 新しいパスワードはシステムに受け付けられませんでした。
users-password-refused-why = 新しいパスワードはシステムに受け付けられませんでした: { $reason }
users-password-failed = パスワードは変更されませんでした。
users-password-failed-why = パスワードは変更されませんでした: { $reason }
users-password-cancel = キャンセル
users-password-set = パスワードを変更
users-password-done = パスワードを変更しました。これからは新しいパスワードを使ってください。
users-password-wallet = 保存したパスワードのウォレットは、まだ古いパスワードのままです。サインイン時に引き続き開くように、同じ新しいパスワードを設定してください。
users-password-wallet-open = ウォレットのパスワードを変更…
users-password-wallet-failed = ウォレットが応答しません。
users-password-close = 閉じる

## Your fingerprints. Shown only if the computer has a reader.

users-fingerprints = 指紋
users-fingers = 登録した指
users-fingers-none = まだ指が登録されていません。
users-fingers-add = 指を追加…
users-fingers-delete = 削除
users-fingers-delete-name = 削除: { $finger }
users-fingers-delete-title = この指紋を削除しますか?
users-fingers-delete-text = この指の登録が削除されます。いつでももう一度追加できます。
users-fingers-delete-not-allowed = 削除されませんでした: パスワードが必要です。
users-fingers-delete-failed = 指紋を削除できませんでした。
users-finger-left-thumb = 左手の親指
users-finger-left-index = 左手の人差し指
users-finger-left-middle = 左手の中指
users-finger-left-ring = 左手の薬指
users-finger-left-little = 左手の小指
users-finger-right-thumb = 右手の親指
users-finger-right-index = 右手の人差し指
users-finger-right-middle = 右手の中指
users-finger-right-ring = 右手の薬指
users-finger-right-little = 右手の小指

## Adding a finger. "Swipe": for readers that a finger is drawn over.

users-finger-title = 指を追加
users-finger-which = どの指ですか?
users-finger-hint = パスワードを求められることがあります。その後、この指でリーダーに数回触れてください。
users-finger-hint-swipe = パスワードを求められることがあります。その後、この指をリーダーの上で数回滑らせてください。
users-finger-cancel = キャンセル
users-finger-start = 開始
users-finger-waiting = リーダーを待っています。先にパスワードを求められることがあります。
users-finger-ready = この指でリーダーに触れてから、離してください。
users-finger-ready-swipe = この指をリーダーの上で滑らせてください。
users-finger-passed = 読み取れました。指を離し、毎回少し位置を変えてもう一度触れてください。
users-finger-passed-swipe = 読み取れました。もう一度指を滑らせてください。
users-finger-again = 読み取れませんでした。もう一度お試しください。
users-finger-too-short = 短すぎました。もう少し長く指を置いてください。
users-finger-too-short-swipe = 短すぎました。指全体をゆっくり滑らせてください。
users-finger-not-centered = 指がリーダーの中央にありませんでした。もう一度お試しください。
users-finger-lift = 指を離してから、もう一度お試しください。
users-finger-count = { $passed } / { $needed }
users-finger-count-only = { $passed }
users-finger-done = この指が登録されました。
users-finger-another = 別の指を追加
users-finger-close = 閉じる
users-finger-not-allowed = 追加されませんでした: パスワードが必要です。
users-finger-in-use = 別のプログラムがリーダーを使用しています。しばらくしてからもう一度お試しください。
users-finger-duplicate = この指はすでに登録されています。別のユーザーの指として登録されている可能性もあります。
users-finger-full = これ以上指を登録できません。先に 1 本削除してください。
users-finger-no-reader = リーダーが見つからなくなりました。指は追加されませんでした。
users-finger-failed = 指を追加できませんでした。もう一度お試しください。
users-others = ほかのユーザー
users-others-list = ユーザー
users-others-none = このコンピューターにほかのユーザーはいません。
users-add = ユーザーを追加…
users-manage = 管理…
users-manage-name = 管理: { $name }
users-manage-title = ユーザーの管理
users-no-password = パスワードがなく、サインインできません
users-make-administrator = 管理者にする
users-make-standard = 標準にする
users-be-standard = 標準にする…
users-be-standard-title = 自分のアカウントを標準にしますか?
users-be-standard-text = システムの変更には、ほかの管理者のパスワードが必要になります。自分を管理者に戻すときも同じです。
users-last-administrator = サインインできる最後の管理者です。先にほかのユーザーを管理者にしてください。
users-last-administrator-you = あなたはサインインできる最後の管理者です。変更するには、先にほかのユーザーを管理者にしてください。
users-waiting = お待ちください。パスワードを求められることがあります。
users-not-allowed-administrator = 変更されませんでした: 管理者のパスワードが必要です。
users-give-password = 新しいパスワード…
users-give-password-hint = 新しいパスワードを本人に伝えてください。保存したパスワードのウォレットは古いパスワードのままです。
users-delete-label = このユーザーを削除
users-delete = 削除…
users-delete-text = このユーザーはサインインできなくなります。
users-delete-files = ファイルもすべて削除する
users-delete-keep-hint = ファイルはこのコンピューターに残ります。次に追加するユーザーが開ける場合があります。
users-delete-now = ユーザーを削除
users-delete-files-text = このユーザーのホームフォルダーの中身もすべて削除されます。元に戻すことはできません。
users-delete-files-now = ユーザーとファイルを削除
users-delete-signed-in = 削除されませんでした: このユーザーはサインイン中です。先にサインアウトする必要があります。
users-add-title = ユーザーを追加
users-add-login = サインインに使う名前
users-add-login-hint = 半角の小文字 a～z、数字、-、_ が使えます。後から変更できません。
users-add-administrator = 管理者: システムを変更できます
users-add-now = ユーザーを追加
users-add-exists = この名前はすでに使われています。別の名前にしてください。
users-add-folder = フォルダー { $folder } がすでにあります。削除したユーザーのものかもしれません。サインインに使う名前を変えてください。
users-add-not-allowed = 追加されませんでした: 管理者のパスワードが必要です。
users-add-no-password = ユーザーを追加しましたが、まだパスワードがなく、サインインできません。「管理…」で設定してください。
users-add-failed = ユーザーを追加できませんでした。
