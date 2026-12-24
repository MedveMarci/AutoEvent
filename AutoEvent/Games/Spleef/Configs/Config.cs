using System.Collections.Generic;
using System.ComponentModel;
using AutoEvent.API;
using AutoEvent.API.Enums;
using AutoEvent.Interfaces;
using CustomPlayerEffects;
using InventorySystem.Items;
using PlayerRoles;
using UnityEngine;

namespace AutoEvent.Games.Spleef;

public class Config : EventConfig
{
    [Description("How long the round should last.")]
    public int RoundDurationInSeconds { get; set; } = 120;

    [Description("The amount of health platforms have. Set to -1 to make them invincible.")]
    public float PlatformHealth { get; set; } = 1;

    [Description("A list of loadouts for spleef if a little count of players.")]
    public List<Loadout> PlayerLittleLoadouts { get; set; } =
    [
        new()
        {
            Roles = new Dictionary<RoleTypeId, int>
            {
                { RoleTypeId.ClassD, 100 }
            },
            Items = [ItemType.GunCom45],

            Effects =
            [
                new EffectData { Type = nameof(FogControl), Duration = 0, Intensity = 1 }
            ],

            InfiniteAmmo = AmmoMode.InfiniteAmmo
        }
    ];

    [Description("A list of loadouts for spleef if a normal count of players.")]
    public List<Loadout> PlayerNormalLoadouts { get; set; } =
    [
        new()
        {
            Roles = new Dictionary<RoleTypeId, int>
            {
                { RoleTypeId.ClassD, 100 }
            },
            Items = [ItemType.GunCOM18],

            Effects =
            [
                new EffectData { Type = nameof(FogControl), Duration = 0, Intensity = 1 }
            ],

            InfiniteAmmo = AmmoMode.InfiniteAmmo
        }
    ];

    [Description("A list of loadouts for spleef if a big count of players.")]
    public List<Loadout> PlayerBigLoadouts { get; set; } =
    [
        new()
        {
            Roles = new Dictionary<RoleTypeId, int>
            {
                { RoleTypeId.ClassD, 100 }
            },
            Items = [ItemType.GunCOM15],

            Effects =
            [
                new EffectData { Type = nameof(FogControl), Duration = 0, Intensity = 1 }
            ],

            InfiniteAmmo = AmmoMode.InfiniteAmmo
        }
    ];

    public Config()
    {
        AvailableMaps ??= [];

        if (AvailableMaps.Count >= 1) return;
        AvailableMaps.Add(new MapChance("Spleef", new Vector3(0f, 40f, 0f)));
        AvailableMaps.Add(new MapChance("Spleef_Xmas2024", new Vector3(0f, 40f, 0f), season: SeasonFlags.Christmas));
    }
}