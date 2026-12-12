# MonkeMessaging
[![GitHub Downloads](https://img.shields.io/github/downloads/Olibobs81/MonkeMessaging/total)](https://github.com/Olibobs81/MonkeMessaging/releases)

A Gorilla Tag mod that adds friends, room joining, and direct messages to the in-game computer. It replaces the Banana Mail screen when you press the banana button, and you can still open normal Banana Mail from Settings (or Option 3 on the setup screen).
## what the mod does ig
- direct messaging with end-to-end encryption
- friends list, friend requests, and blocking
- see when friends are online and join their room straight from the computer
- room code privacy settings (Friends, Public Only, or Hidden)
- banana light flashes when you have unread stuff
- optional chat filter no one is gonna use
- recovery code for if you switch PCs (just gives you back your account because your encryption key and account stuff are stored locally in your appdata because i couldnt think of a better way to do it)
- view and send messages in the mod via https://monke-messaging.olibobs.workers.dev/app when you sign in
- you can report people to me via it if you want to
## installation stuff just as normal
1. Make sure you have BepInEx installed for Gorilla Tag
2. Download `MonkeMessaging.dll` from the Releases page
3. Put it into your`\BepInEx\plugins` in your games directory
4. Launch the game, open the computer, and press the banana button to pick whatever username you want to use
## basic stuff on how to use it etc
- `Up / Down` - move cursor or scroll chat
- `Enter` - select / send message
- `Option 1` - space bar when typing in chat
- `Option 2` - join friend's room (or report them if they aren't in a joinable room and your message box is empty)
- `Option 3` / `Backspace` - back or exit
- `Letters on the keyboard` - the letter you press which is pretty obvious lol
- `Banana button` - open/close from any menu
## privacy stuff so people trust me tbh
Messages are encrypted on your PC before being sent to the server, so the server only stores encrypted text. The server stores your PlayFab ID(dont worry i cant do anything with this), username, friends/block list, and encrypted messages (messages can never be viewed on the server unless a user is reported).
If you report someone, your mod sends the decryption keys for recent messages in that chat so i can figure out what their fate is.(if its valid) People that break rules can be muted or banned.
## Disclaimer
This product is not affiliated with Another Axiom Inc. or its videogames Gorilla Tag and Orion Drift and is not endorsed or otherwise sponsored by Another Axiom. Portions of the materials contained herein are property of Another Axiom. ©2021 Another Axiom Inc.
