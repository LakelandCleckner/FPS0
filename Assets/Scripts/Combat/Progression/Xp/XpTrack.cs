using System;
using UnityEngine;

namespace Combat.Progression
{
    // A level and XP counter for one XP type.
    [Serializable]
    public class XpTrack
    {
        [SerializeField] private XpTypeSO type;
        [SerializeField] private int level = 1;
        [SerializeField] private float xp;

        public XpTypeSO Type => type;
        public int Level => level;
        public float Xp => xp;
        public float Needed => type != null ? type.Needed(level) : 0f;
        public float Progress => type == null || type.IsCapped(level) ? 1f : Mathf.Clamp01(xp / Needed);

        // Fired once per level gained, with the new level.
        public event Action<XpTrack, int> LevelledUp;
        public event Action<XpTrack> Changed;

        public XpTrack() { }

        public XpTrack(XpTypeSO type, int level = 1, float xp = 0f)
        {
            this.type = type;
            this.level = Mathf.Max(1, level);
            this.xp = Mathf.Max(0f, xp);
        }

        // Returns levels gained.
        public int Add(float amount)
        {
            if (type == null || amount <= 0f) return 0;
            int from = level;
            int gained = type.Add(ref level, ref xp, amount);
            for (int l = from + 1; l <= level; l++) LevelledUp?.Invoke(this, l);
            Changed?.Invoke(this);
            return gained;
        }

        // Level and XP as saved, without level-up events.
        public void Restore(int level, float xp)
        {
            this.level = Mathf.Max(1, level);
            if (type != null && type.maxLevel > 0) this.level = Mathf.Min(this.level, type.maxLevel);
            this.xp = Mathf.Max(0f, xp);
            Changed?.Invoke(this);
        }

        // Straight to a level with no XP; fires LevelledUp for each level passed.
        public void SetLevel(int target)
        {
            if (type != null && type.maxLevel > 0) target = Mathf.Min(target, type.maxLevel);
            target = Mathf.Max(1, target);
            int from = level;
            level = target;
            xp = 0f;
            for (int l = from + 1; l <= level; l++) LevelledUp?.Invoke(this, l);
            Changed?.Invoke(this);
        }
    }
}
