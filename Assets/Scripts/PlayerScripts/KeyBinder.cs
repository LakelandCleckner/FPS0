using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Puts the player's keys on one set of input actions, and again whenever a key setting changes.
public sealed class KeyBinder : IDisposable
{
    private sealed class Link
    {
        public KeySetting Setting;
        public InputAction Action;
        // Bindings are found by id, since adding one moves the others
        public readonly Guid[] Bindings = new Guid[KeySetting.Slots];

        public void Apply()
        {
            var keys = Setting.Value;
            for (int slot = 0; slot < KeySetting.Slots; slot++)
            {
                int at = IndexOf(Bindings[slot]);
                if (at >= 0 && Action.bindings[at].effectivePath != keys[slot]) Action.ApplyBindingOverride(at, keys[slot]);
            }
        }

        private int IndexOf(Guid id)
        {
            var all = Action.bindings;
            for (int i = 0; i < all.Count; i++) if (all[i].id == id) return i;
            return -1;
        }
    }

    private readonly List<Link> links = new List<Link>();

    // Adds a binding for each spare key, so no action may be on yet.
    public KeyBinder(InputActionAsset actions)
    {
        foreach (var setting in GameSettings.Keys)
        {
            var action = actions.FindAction(setting.Action);
            int at = action != null ? KeyBinding(action, setting.Part) : -1;
            if (at < 0)
            {
                Debug.LogError($"[Input] {setting.Name} has no keyboard or mouse binding on {setting.Action}, so its key can't be changed.");
                continue;
            }
            var link = new Link { Setting = setting, Action = action };
            link.Bindings[0] = action.bindings[at].id;
            var spare = setting.Part == null ? action.AddBinding("") : action.ChangeBinding(at).InsertPartBinding(setting.Part, "");
            link.Bindings[1] = spare.binding.id;
            links.Add(link);
            link.Apply();
            setting.Changed += link.Apply;
        }
    }

    public void Dispose()
    {
        foreach (var link in links) link.Setting.Changed -= link.Apply;
        links.Clear();
    }

    private static int KeyBinding(InputAction action, string part)
    {
        var all = action.bindings;
        for (int i = 0; i < all.Count; i++)
            if (KeyNames.IsKey(all[i].path) && (part == null ? !all[i].isPartOfComposite : all[i].isPartOfComposite && all[i].name == part)) return i;
        return -1;
    }
}
