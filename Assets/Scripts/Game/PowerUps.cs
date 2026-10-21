using UnityEngine;

namespace Friendslop.Game
{
    public enum PowerUpType
    {
        BlurBomb,
        SlowTrap,
        BigDig,
        ScreenShake,
        ReverseControls,
        IceFloor,
        SpeedBoost,
    }

    public struct PowerUpInfo
    {
        public string name;
        public string icon;          // short glyph drawn inside the HUD badge
        public Color color;          // orb + badge color
        public float duration;
        public bool hitsOthers;      // true: everyone except the grabber; false: the grabber
        public string description;
    }

    public static class PowerUps
    {
        public static readonly PowerUpType[] All =
        {
            PowerUpType.BlurBomb, PowerUpType.SlowTrap, PowerUpType.BigDig, PowerUpType.ScreenShake,
            PowerUpType.ReverseControls, PowerUpType.IceFloor, PowerUpType.SpeedBoost,
        };

        // Tuning values the effects read
        public const float SlowMultiplier = 0.5f;
        public const float SpeedMultiplier = 1.5f;
        public const int BigDigRadiusBonus = 1; // added to the shovel's radius: 1x1 -> 3x3 crater
        public const int MaxDigRadius = 3;      // 5x5, even with Big Dig on a wide shovel

        public static PowerUpInfo Get(PowerUpType type) => type switch
        {
            PowerUpType.BlurBomb => new PowerUpInfo { name = "Blur Bomb", icon = "~", color = new Color(0.3f, 0.45f, 1f), duration = 5f, hitsOthers = true, description = "Everyone else can't see straight" },
            PowerUpType.SlowTrap => new PowerUpInfo { name = "Slow Trap", icon = "S", color = new Color(0.55f, 0.35f, 0.15f), duration = 4f, hitsOthers = true, description = "Everyone else is stuck in mud" },
            PowerUpType.BigDig => new PowerUpInfo { name = "Big Dig", icon = "D", color = new Color(1f, 0.8f, 0.15f), duration = 5f, hitsOthers = false, description = "Bigger dig radius" },
            PowerUpType.ScreenShake => new PowerUpInfo { name = "Screen Shake", icon = "!!", color = new Color(1f, 0.25f, 0.2f), duration = 3f, hitsOthers = true, description = "Everyone else's aim goes wild" },
            PowerUpType.ReverseControls => new PowerUpInfo { name = "Reverse Controls", icon = "<>", color = new Color(0.3f, 0.95f, 0.35f), duration = 4f, hitsOthers = true, description = "Everyone else's left and right are flipped" },
            PowerUpType.IceFloor => new PowerUpInfo { name = "Ice Floor", icon = "*", color = new Color(0.75f, 0.95f, 1f), duration = 5f, hitsOthers = true, description = "Everyone else slides around" },
            PowerUpType.SpeedBoost => new PowerUpInfo { name = "Speed Boost", icon = ">>", color = new Color(0.2f, 0.85f, 1f), duration = 6f, hitsOthers = false, description = "+50% speed" },
            _ => new PowerUpInfo { name = type.ToString(), icon = "?", color = Color.white, duration = 3f },
        };
    }
}
