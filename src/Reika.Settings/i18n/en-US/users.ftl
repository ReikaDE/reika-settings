# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# Settings > Users.

users-you = Your account
users-picture = Picture
users-picture-change = Change picture…
users-picture-remove = Remove picture
# The title of the file dialog.
users-picture-choose = Choose a picture
# The kind of files in the file dialog.
users-picture-files = Pictures
users-picture-unreadable = This file cannot be read as a picture. Try a PNG or JPEG file.
users-name = Name
users-name-save = Save
users-name-hint = Shown in the launcher and on the lock screen. The name you sign in with stays the same.
users-type = Account type
users-type-administrator = Administrator
users-type-standard = Standard
users-password = Password
users-password-change = Change password…
users-not-allowed = Not changed: this account may not change it.
users-failed = The change did not work.
users-no-service = The users of this computer cannot be reached. The package accountsservice may be missing.

## Changing your password

users-password-title = Change password
users-password-present = Current password
users-password-new = New password
users-password-again = New password again
users-password-wallet-hint = A wallet that opens when you sign in keeps the old password until you change it there, too.
users-password-caps-lock = Caps Lock is on.
users-password-differ = The new passwords are not the same. Type the second one again.
users-password-wrong = The current password is wrong.
users-password-refused = The system does not accept the new password.
# $reason: the system's words, in English.
users-password-refused-why = The system does not accept the new password: { $reason }
users-password-failed = The password was not changed.
# $reason: the system's words, in English.
users-password-failed-why = The password was not changed: { $reason }
users-password-cancel = Cancel
users-password-set = Change password
users-password-done = Your password is changed. Use the new one from now on.
users-password-wallet = Your wallet with saved passwords still has the old one. Give it the same new password, so that it keeps opening when you sign in.
users-password-wallet-open = Change the wallet's password…
users-password-wallet-failed = The wallet does not answer.
users-password-close = Close

## Your fingerprints. Shown only if the computer has a reader.

users-fingerprints = Fingerprints
users-fingers = Your fingers
users-fingers-none = The reader does not know any of your fingers yet.
users-fingers-add = Add finger…
users-fingers-delete = Delete
# For screen readers. $finger: the finger's name.
users-fingers-delete-name = Delete: { $finger }
users-fingers-delete-title = Delete this fingerprint?
users-fingers-delete-text = The reader forgets this finger. You can add it again at any time.
users-fingers-delete-not-allowed = Not deleted: this needs your password.
users-fingers-delete-failed = The fingerprint was not deleted.
users-finger-left-thumb = Left thumb
users-finger-left-index = Left index finger
users-finger-left-middle = Left middle finger
users-finger-left-ring = Left ring finger
users-finger-left-little = Left little finger
users-finger-right-thumb = Right thumb
users-finger-right-index = Right index finger
users-finger-right-middle = Right middle finger
users-finger-right-ring = Right ring finger
users-finger-right-little = Right little finger

## Adding a finger. "Swipe": for readers that a finger is drawn over.

users-finger-title = Add a finger
users-finger-which = Which finger?
users-finger-hint = You may be asked for your password. After that, touch the reader several times with this finger.
users-finger-hint-swipe = You may be asked for your password. After that, draw this finger over the reader several times.
users-finger-cancel = Cancel
users-finger-start = Start
users-finger-waiting = Waiting for the reader. You may be asked for your password first.
users-finger-ready = Touch the reader with this finger, then lift it.
users-finger-ready-swipe = Draw this finger over the reader.
users-finger-passed = Good. Lift the finger, then touch the reader again, a little differently each time.
users-finger-passed-swipe = Good. Draw the finger over the reader again.
users-finger-again = That could not be read. Try again.
users-finger-too-short = That was too short. Leave the finger on the reader a little longer.
users-finger-too-short-swipe = That was too short. Draw the whole finger over the reader, slowly.
users-finger-not-centered = The finger was not in the middle of the reader. Try again.
users-finger-lift = Lift the finger, then try again.
# $passed and $needed: numbers of good touches.
users-finger-count = { $passed } of { $needed }
# When the reader does not say how many it needs.
users-finger-count-only = { $passed }
users-finger-done = The reader knows this finger now.
users-finger-another = Add another
users-finger-close = Close
users-finger-not-allowed = Not added: this needs your password.
users-finger-in-use = Another program is using the reader. Try again in a moment.
users-finger-duplicate = The reader knows this finger already, perhaps for another user.
users-finger-full = The reader has no room for another finger. Delete one first.
users-finger-no-reader = The reader is no longer there. The finger was not added.
users-finger-failed = The finger was not added. Try again.

## The other users, and account types

users-others = Other users
# The label beside the list.
users-others-list = Users
users-others-none = There is nobody else on this computer.
users-add = Add user…
users-manage = Manage…
# For screen readers. $name: the user's name.
users-manage-name = Manage: { $name }
users-manage-title = Manage user
# In place of the account type: a user who cannot sign in.
users-no-password = Has no password and cannot sign in
users-make-administrator = Make administrator
users-make-standard = Make standard
# Your own account; a question follows.
users-be-standard = Make standard…
users-be-standard-title = Make your account standard?
users-be-standard-text = After this, changing the system needs another administrator's password, also to make you an administrator again.
users-last-administrator = This is the last administrator who can sign in. Make somebody else an administrator first.
users-last-administrator-you = You are the last administrator who can sign in. Make somebody else an administrator first to change this.
users-waiting = Waiting. You may be asked for a password.
users-not-allowed-administrator = Not changed: this needs an administrator's password.
users-give-password = New password…
users-give-password-hint = Tell them the new password. A wallet with their saved passwords keeps the old one.
users-delete-label = Delete this user
users-delete = Delete…
users-delete-text = After this, they cannot sign in anymore.
users-delete-files = Also delete all their files
users-delete-keep-hint = Their files stay on this computer. The next user you add may be able to open them.
users-delete-now = Delete user
users-delete-files-text = Everything in this user's home folder is deleted, too. It cannot be brought back.
users-delete-files-now = Delete user and files
users-delete-signed-in = Not deleted: this user is signed in. They have to sign out first.

## Adding a user

users-add-title = Add a user
users-add-login = Name for signing in
users-add-login-hint = Lowercase letters a to z, digits, - and _. It cannot be changed later.
users-add-administrator = Administrator: may change the system
users-add-now = Add user
users-add-exists = This name for signing in is taken. Choose another one.
# $folder: the folder's path.
users-add-folder = The folder { $folder } is there already, perhaps from a deleted user. Choose another name for signing in.
users-add-not-allowed = Not added: this needs an administrator's password.
users-add-no-password = The user is added, but has no password yet and cannot sign in. Give them one with "Manage…".
users-add-failed = The user was not added.
