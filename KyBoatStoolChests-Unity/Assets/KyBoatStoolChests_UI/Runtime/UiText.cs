// UiText.cs - the mod's player-facing English texts, shared by the game and the Unity preview.

using System.Collections.Generic;

namespace KyBoatStoolChests.Ui;

/// <summary>
///     Player-facing text of the mod, English only (user rule: no other languages). Shared by the game (registered in
///     Plugin.Awake through KydlCore.Common.Loc) and the Unity preview (English). Every key starts with
///     "kyboatstoolchests_" so it never clashes with another mod.
/// </summary>
internal static class UiText
{
    internal static readonly Dictionary<string, string> En = new()
    {
        { "kyboatstoolchests_menu_title", "KyBoatStoolChests" },
        { "kyboatstoolchests_menu_footer", "Esc to close" },
        { "kyboatstoolchests_resize_title", "Smaller stool chests" },
        {
            "kyboatstoolchests_resize_text",
            "{stacks} stack(s) in {chests} stool chest(s) do not fit the smaller size. If you go on, they are put " +
            "into cargo crates that float where the boat is. Nothing is deleted. Go on?"
        },
        {
            "kyboatstoolchests_resize_admin",
            "Smaller stool chests apply on the server. Stacks that do not fit the smaller size are put into cargo " +
            "crates that float where each boat is. Nothing is deleted. Go on?"
        },
        { "kyboatstoolchests_tab_settings", "Settings" },
        { "kyboatstoolchests_tab_chests", "Chests" },
        { "kyboatstoolchests_page_boat", "The boat you are on" },
        {
            "kyboatstoolchests_page_noboat", "Stand or sit on a Karve, Longship or Ashlands longship to see its chests."
        },
        { "kyboatstoolchests_page_type", "Boat" },
        { "kyboatstoolchests_page_shown", "The boat chest shows" },
        { "kyboatstoolchests_page_slots", "slots used" },
        { "kyboatstoolchests_page_items", "items" },
        { "kyboatstoolchests_page_boatchest", "Boat chest" },
        { "kyboatstoolchests_page_stool", "Stool" },
        { "kyboatstoolchests_page_mast", "Mast overview" },
        { "kyboatstoolchests_page_admin", "Admin" },
        { "kyboatstoolchests_page_admin_only", "Server admins can restore items a boat lost by a glitch here." },
        { "kyboatstoolchests_page_restore", "Restore lost items" },
        {
            "kyboatstoolchests_page_restore_note", "Gives back only items this boat lost without anyone using a " +
                                                   "chest (a glitch). Items a player took out never come back."
        },
        {
            "kyboatstoolchests_page_nothing", "Nothing to restore: every chest of this boat holds what it held when " +
                                              "it was last used."
        },
        { "kyboatstoolchests_page_admin_noboat", "Stand or sit on a boat to check whether it lost items." },
        { "kyboatstoolchests_page_last", "Server answer" },
        { "kyboatstoolchests_window_boat", "Boat inventory (all chests)" },
        { "kyboatstoolchests_window_stool", "Stool chest {0}" },
        { "kyboatstoolchests_hover_boat", "boat inventory" },
        { "kyboatstoolchests_left_one", "{0} chest is in use by other players." },
        { "kyboatstoolchests_left_more", "{0} chests are in use by other players." },
        { "kyboatstoolchests_refuse_server", "The server does not run the stool chests." },
        { "kyboatstoolchests_refuse_boat", "This is not a boat with stool chests." },
        { "kyboatstoolchests_refuse_chest", "The boat has no chest {0}." },
        { "kyboatstoolchests_refuse_far", "You are too far from the boat." },
        { "kyboatstoolchests_refuse_lost", "A chest of this boat lost items, an admin restores it first (F6)." },
        { "kyboatstoolchests_refuse_taken", "Another player uses this chest." },
        { "kyboatstoolchests_refuse_all", "Every chest of this boat is in use by other players." },
        { "kyboatstoolchests_refuse_open", "Another player has the boat chest open." },
        { "kyboatstoolchests_admin_asked", "Restore asked, waiting for the server" },
        { "kyboatstoolchests_admin_stand", "Stand on a boat first" },
        { "kyboatstoolchests_admin_only", "Only admins may restore chests" },
        { "kyboatstoolchests_admin_unknown", "That boat is not known to the server" },
        { "kyboatstoolchests_admin_none", "This boat has no stool chests" },
        { "kyboatstoolchests_admin_open", "Someone has the boat chest open, try again when it is closed" },
        { "kyboatstoolchests_admin_done", "Restored {0} chests ({1} items came back)" },
        { "kyboatstoolchests_admin_nothing", "Nothing to restore: every chest matches its last legitimate content" }
    };


    /// English text (the Unity preview; the game reads the same table through KydlCore.Common.Loc).
    internal static string English(string key)
    {
        string s;
        return En.TryGetValue(key, out s) ? s : key;
    }
}
