using System;
using System.Collections.Generic;
using UnityEngine;

namespace Neon
{
    public enum Aim { Row, First, Cross, All, Mask, Self, AdjacentRows, Nearest }
    public enum Effect { Damage, Shield, Charge, Mark, Stun, Move, Heal, Burn, Fracture, Summon }
    public enum Cue { Slash, Laser, Thunder, Burst, Ward, Dash, Ember, Drone }
    [Serializable]
    public sealed class Beat
    {
        public float time = .12f;
        public Effect effect;
        public Aim aim;
        public Cue cue;
        public int power = 40;
        public float duration = 2;
        public int mask = 0x0660;
        public AudioClip sound;
        public Sprite sprite;
    }

    [Serializable]
    public sealed class Skill
    {
        public string id = "pulse", title = "脉冲", description = "贯穿当前横排";
        public int cost = 2;
        public float recovery = .32f, cancelAt = .18f;
        public Color tint = new Color(.2f,.94f,.93f);
        public Sprite icon;
        public List<Beat> beats = new List<Beat> { new Beat() };
    }

    [Serializable]
    public sealed class Feel
    {
        public int health = 180, maxEnergy = 6, bullet = 6, blade = 23;
        public float energyRegen = 1.16f, shuffle = 1.25f;
        public float move = .112f, repeat = .15f, buffer = .16f;
        public float dashDuration = .135f, dashCooldown = .93f, invincible = .205f, perfect = .175f;
        public int dashDistance = 2;
        public float shotInterval = .225f, windup = .078f, recovery = .33f, cancel = .155f, comboWindow = .64f;
        public float hitStop = .04f, shake = 3.5f, flash = .092f, knockback = 5, pace = 1;
        public float perspective = 1, cameraFollow = 1, cameraPunch = 1, lensFx = 1;
        public AnimationCurve ease = AnimationCurve.EaseInOut(0,0,1,1);
    }

    [Serializable]
    public sealed class EnemySpec
    {
        public string title = "巡逻机";
        public int hp = 135, damage = 13;
        public float delay = 1.25f, warning = .95f, cooldown = 1.65f;
    }

    [CreateAssetMenu(fileName = "CombatBook", menuName = "霓虹断层/战斗数据库")]
    public sealed class CombatBook : ScriptableObject
    {
        public const string Path = "Assets/Game/Resources/Neon/CombatBook.asset";
        public Feel feel = new Feel();
        public List<Skill> skills = new List<Skill>();
        public List<string> deck = new List<string>();
        public List<EnemySpec> enemies = new List<EnemySpec>();
        public Skill Find(string id) => skills.Find(s => s != null && s.id == id);
    }

    // Bound at the application composition root. No UnityEditor dependency at runtime.
    public static class LabBridge
    {
        public static Action<string> Preview; // id or null -> reset a target dummy encounter
        public static Action Exit;
        public static Func<string> Status;
        public static void Unbind() { Preview = null; Exit = null; Status = null; }
    }
}
