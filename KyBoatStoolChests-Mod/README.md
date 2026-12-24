# KyBoatStoolChests

Every stool on the Karve, the Longship and the Ashlands longship gets its own chest, and the mast shows all chests of the boat as one inventory.

## Features
- **One chest per stool:** look at a stool and press **Shift + E**. Plain **E** still sits you down. It works at any speed.
- **Boat inventory:** press **Shift + E** at the mast to see and sort everything the boat carries.
- **Several players at once:** each chest is locked only while somebody has it open.
- **Size follows the boat:** at least 5x2 slots, and as big as the boat chest when another mod enlarges it (up to 8 columns).
- **Tidy on close:** stacks are merged and moved to the top left.
- **Nothing is lost:** items are saved with the boat. When it breaks they float in cargo crates. A journal with a copy per world save lets an admin bring back items lost by a glitch (F6, page Chests).
- **Gamepad:** hold LT + LB and press X. Not tested with a real controller yet.

## Settings
Press **F6** and pick KyBoatStoolChests, or edit `BepInEx/config/com.kydldev.KyBoatStoolChests.cfg`.

| Setting | Default | What it does |
|---|---|---|
| Enable Mod | true | The whole mod |
| Deposit Order | From Top | Where stored items go: From Top, From Bottom or Game |
| Stool Chest Size Follows Boat Chest | true | Off: the smallest size of the boat. It asks first when items would not fit; they then float in cargo crates |
| Enable Stool Chest Crafting | false | Mods that craft from chests also use the stool chests |
| Open Stool Chest Key, Open Stool Chest Pad | Shift + E, LT + LB + X | Your own key and button |
| DebugLog / Enable | false | Detailed log lines for bug reports |

The FAQ on the mod page explains every setting and answers the how-to and troubleshooting questions.

## Multiplayer
The **server** needs the mod and KydlCore. Players who also have it use Shift + E.

Players without it, console players included, reach the chests through the boat chest: sit on a stool and open the boat chest to get that stool's chest, or sit at the mast for the overview. Is the stool too far away? Stand up again and open the boat chest within a minute. Only one such player per boat at a time.

---

![KydlDev](https://raw.githubusercontent.com/kydlDev/.github/main/branding/KydlDev-banner-960x240.png)

## Get help and stay in touch
Questions, bug reports, ideas or mod requests? Come say hi in the **KydlDev Discord**: **https://discord.gg/tX2CcTNC4W**
Everyone is welcome, and it is the quickest way to reach me. Source code and issues: https://github.com/kydlDev
