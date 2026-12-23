# Changelog

## 1.0.0
- Unit tests: 152
- Integration tests: 91
- TestLab tests: 85
- Visual tests: 1
- Gamepad: Controls > Open Stool Chest Pad (default hold LT + LB, press X) opens the chest of the stool or mast you look at, the same as the key; the hover text shows its button glyphs while a gamepad is in use. Before, the hover named the game's alternative interact, which did nothing. Not tested with a real controller.
- On a dedicated server, items put into a stool chest could vanish a few seconds later: the game of the player whose boat it is sent back its older copy of the boat, and the server took it. The server's writes now always win, so the player's game takes the server's chests. Found from a test where 14 of 24 deposited stacks were lost; the server's journal still held all 24 (an admin gets them back with Restore on the F6 Chests page).
- A stool chest is written into the boat once, when you close its window (until then the server keeps what you put in). If another player has the boat chest open at that moment, the write waits until they close it, so neither player's items can replace the other's; meanwhile the stool chest stays locked (opening it again shows your items). A world save, a breaking boat and a shrinking stool chest write the waiting items first. Crafting from stool chests follows the same rule and always uses what the chest holds now, also items still waiting.
- A stool chest that a player has open is not available for crafting. When someone opens it, the crafting of every player who could use it drops it at once and tells the server so; the window shows its items as soon as those answers are in (one network round trip, no wait at all when nobody near crafts from it, at most 1.5 seconds for a player who does not answer). A craft clicked before that still gets its materials, and the window opens without them. Items a mod stores into an open stool chest go into a cargo crate at the boat.
- When the boat chest gets smaller (another mod's setting) and the stool chests follow it, the stacks that no longer have a cell go into cargo crates at the boat, without a question (the boat chest is already smaller). An open stool chest window shows the smaller chest at once. Chests left too big before this version are fixed when the server starts. A boat chest resized with AzuContainerSizes is followed at once: the stool chests and the server have the new size within a moment, no longer after several seconds.
- An admin of a dedicated server gets the admin part of the F6 Chests page (the Restore button) and the confirmation when the stool chests get smaller. The check is KydlCore's `KyAdmin`, which also counts an admin written in adminlist.txt as the bare Steam number.
- A boat chest that another mod resizes while the game runs is noticed within two seconds, in both directions: the stool chests, the F6 page and the server follow.
- On a dedicated server without the mod that enlarges the boat chest, an admin's game tells the server the size of the boat chest. The server takes it only from an admin and keeps it, so the stool chests get the same size there.
- General > Stool Chest Size Follows Boat Chest (default on): off keeps the stool chests at the smallest size of the boat. Items that no longer fit go into cargo crates after you confirm. On a server nothing changes before the admin who switched it answers yes; answering no switches it back and nothing moved.
- AzuContainerSizes: changing a boat chest's size while playing now lasts. AzuContainerSizes resizes only the chest's inventory, and the game puts that back to the chest's own size every time the boat moves; the boat chests of the supported boats now keep the new size. The stool chests follow the boat chest's own size, no longer the rows an item happens to sit in.
- General > Enable Stool Chest Crafting is always in the config; it only works while a mod that crafts from chests is active.
- General > Deposit Order: items stored without a chosen cell go to the first free cell from the top (default), from the bottom, or as the game decides.
- The key that opens a stool chest is your own setting (Controls > Open Stool Chest Key, default Shift+E).
- First version: one chest per stool on the Karve, Longship and Ashlands longship, Shift+E to open it, a mast overview called Boat inventory (all chests), a lock per stool chest, console players served through the boat chest, cargo crates when the boat breaks, a journal of every chest (with the world id) and an admin restore button.
- Stool chests are at least 5x2 and copy the size of the boat chest when a mod makes it bigger.
- A chest is tidied when you close it.
- A journal snapshot per world save, so a loaded world backup is not mistaken for lost items.
- With a mod that crafts from chests: an option (off by default) to use the stool chests too.
- Boat chests another mod enlarged are followed; stool chests have at most 8 columns.
- Players without the mod can join a server that has it.

### Changed
- The code that starts the mod, adds its F6 page and reads the settings of older versions comes from KydlCore 1.3.0 instead of an own copy. Nothing changes while you play.
