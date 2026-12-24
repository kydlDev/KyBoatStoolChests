# Changelog

## 1.0.0
- First release.
- One chest per stool on the Karve, Longship and Ashlands longship. Look at a stool and press Shift+E to open its chest.
- The mast opens an overview called Boat inventory, with all chests of the boat in one window.
- The key is your own setting (Controls > Open Stool Chest Key).
- Gamepad: Controls > Open Stool Chest Pad (default hold LT + LB, press X) does the same as the key. The hover text shows its button glyphs while a gamepad is in use. Not tested with a real controller.
- Stool chests are at least 5x2 and copy the size of the boat chest when a mod makes it bigger, up to 8 columns. A size that changes while you play (AzuContainerSizes, for example) is followed within two seconds, in both directions.
- General > Stool Chest Size Follows Boat Chest (default on): off keeps the stool chests at the smallest size of the boat.
- Items that no longer fit when the chests get smaller go into cargo crates at the boat. When you make them smaller with the setting, the mod asks first; on a server only an admin can answer.
- General > Deposit Order: items stored without a chosen cell go to the first free cell from the top (default), from the bottom, or as the game decides.
- A chest is tidied when you close it.
- A lock per stool chest: one player at a time has a chest open, the other chests of the boat stay free.
- When the boat breaks, the items of every stool chest float in cargo crates.
- General > Enable Stool Chest Crafting (off by default): with a mod that crafts from chests, the stool chests count too. A chest that a player has open is left out until it is closed.
- Every chest is kept in a journal, with a snapshot per world save. An admin brings lost items back with the Restore button on the F6 Chests page.
- An admin of a dedicated server has the admin part of the F6 Chests page. On a server without the mod that enlarges the boat chest, the admin's game tells the server its size.
- Works on dedicated servers. Players without the mod can join a server that has it, and console players reach the items through the boat chest.
- Unit tests: 157
- Integration tests: 100
- TestLab tests: 67 in the suite, run 3 times in a row in the game on this build, all passed
- Visual tests: 1
