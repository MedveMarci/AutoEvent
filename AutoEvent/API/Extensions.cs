using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AdminToys;
using AutoEvent.API.Enums;
using AutoEvent.ApiFeatures;
using AutoEvent.Integrations.Audio;
using AutoEvent.Integrations.MapEditor;
using CustomPlayerEffects;
using Footprinting;
using InventorySystem;
using InventorySystem.Items;
using InventorySystem.Items.Pickups;
using InventorySystem.Items.ThrowableProjectiles;
using LabApi.Features.Wrappers;
using Mirror;
using PlayerRoles;
using PlayerRoles.Ragdolls;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;
using ThrowableItem = InventorySystem.Items.ThrowableProjectiles.ThrowableItem;

namespace AutoEvent.API;

public static class Extensions
{
    public enum LoadoutCheckMethods
    {
        HasRole,
        HasSomeItems,
        HasAllItems
    }

    public static readonly Dictionary<uint, AmmoMode> InfiniteAmmoList = new();
    public static readonly List<uint> InfinityStaminaList = [];

    private static readonly ConcurrentDictionary<ulong, float> InteractableToys = new();

    internal static T PickWeightedRandom<T>(IReadOnlyList<T> items, Func<T, float> weightOf)
    {
        if (items.Count == 1)
            return items[0];

        float roll = Random.Range(0f, items.Sum(weightOf));
        foreach (T item in items)
        {
            roll -= weightOf(item);
            if (roll <= 0f)
                return item;
        }

        return items[items.Count - 1];
    }

    public static void TeleportEnd()
    {
        foreach (Player player in Player.ReadyList)
        {
            player.SetRole(AutoEvent.Singleton.Config.LobbyRole);
            player.GiveInfiniteAmmo(AmmoMode.None);
            player.IsGodModeEnabled = false;
            player.Scale = new Vector3(1, 1, 1);
            player.Position = new Vector3(39.332f, 314.112f, -31.922f);
            InfinityStaminaList.Remove(player.NetworkId);
            player.ClearInventory();
        }
    }

    public static bool IsExistsMap(string schematicName, out string response)
    {
        if (ProjectMerIntegration.IsExistsMap(schematicName))
        {
            response = $"The map {schematicName} exist and can be used.";
            return true;
        }

        response = $"You need to download the {schematicName} map to run this mini-game.\n" + $"Run 'ev update' to download the schematics.";
        return false;
    }

    public static MapObject LoadMap(string schematicName, Vector3 pos, Quaternion rot, Vector3 scale)
    {
        try
        {
            return ProjectMerIntegration.LoadMap(schematicName, pos, rot, scale);
        }
        catch (Exception e)
        {
            LogManager.Error($"An error occured at LoadMap.\n{e}");
        }

        return null;
    }

    public static void UnLoadMap(MapObject mapObject)
    {
        mapObject?.Destroy();
    }

    public static void CleanUpAll()
    {
        foreach (ItemPickupBase item in Object.FindObjectsByType<ItemPickupBase>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            Object.Destroy(item.gameObject);

        foreach (BasicRagdoll ragdoll in Object.FindObjectsByType<BasicRagdoll>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            Object.Destroy(ragdoll.gameObject);
    }

    public static void ServerBroadcast(string text, ushort time)
    {
        Server.SendBroadcast(text, time, global::Broadcast.BroadcastFlags.Normal, true);
    }

    public static void GrenadeSpawn(Vector3 pos, float scale = 1f, float fuseTime = 1f, float radius = 5f)
    {
        if (!InventoryItemLoader.TryGetItem(ItemType.GrenadeHE, out ThrowableItem result))
            return;
        if (result.Projectile is not TimeGrenade projectile)
            return;
        TimeGrenade timeGrenade = Object.Instantiate(projectile, pos, Quaternion.identity);
        timeGrenade.Info = new PickupSyncInfo(result.ItemTypeId, result.Weight, locked: true);
        timeGrenade.PreviousOwner = new Footprint(Player.Host?.ReferenceHub);
        timeGrenade.gameObject.transform.localScale = new Vector3(scale, scale, scale);
        NetworkServer.Spawn(timeGrenade.gameObject);
        timeGrenade.ServerActivate();
        ExplosiveGrenadeProjectile grenadeProjectile = (ExplosiveGrenadeProjectile)Pickup.Get(timeGrenade);
        grenadeProjectile.RemainingTime = fuseTime;
        grenadeProjectile.MaxRadius = radius;
        grenadeProjectile.Base._playerDamageOverDistance = new AnimationCurve(new Keyframe(grenadeProjectile.MaxRadius, 200));
    }

    public static IAudioHandle PlayAudio(string fileName, bool isLoop = false, bool isSpatial = false, float minDistance = 5f, float maxDistance = 5000f, Vector3 speakerPosition = default)
    {
        string filePath = Path.Combine(AutoEvent.Singleton.Config.MusicDirectoryPath, fileName);
        LogManager.Debug($"[PlayAudio] File path: {filePath}");
        if (!File.Exists(filePath) && !MusicManager.IsEmbedded(fileName))
        {
            LogManager.Debug($"[PlayAudio] The music file {fileName} does not exist at path {filePath}");
            return null;
        }

        return SlNaExtensions.PlayAudio(fileName, filePath, isLoop, isSpatial, minDistance, maxDistance, speakerPosition);
    }

    public static IAudioHandle PlayPlayerAudio(Player player, string fileName, bool isLoop = false)
    {
        string filePath = Path.Combine(AutoEvent.Singleton.Config.MusicDirectoryPath, fileName);
        LogManager.Debug($"[PlayPlayerAudio] File path: {filePath}");
        if (!File.Exists(filePath) && !MusicManager.IsEmbedded(fileName))
        {
            LogManager.Debug($"[PlayPlayerAudio] The music file {fileName} does not exist at path {filePath}");
            return null;
        }

        return SlNaExtensions.PlayPlayerAudio(player, fileName, filePath, isLoop);
    }

    extension(Player ply)
    {
        public bool HasLoadout(List<Loadout> loadouts, LoadoutCheckMethods checkMethod = LoadoutCheckMethods.HasRole)
        {
            switch (checkMethod)
            {
                case LoadoutCheckMethods.HasRole:
                    return loadouts.Any(loadout => loadout.Roles.Any(role => role.Key == ply.Role));
                case LoadoutCheckMethods.HasAllItems:
                    return loadouts.Any(loadout => loadout.Items.All(item => ply.Items.Select(itm => itm.Type).Contains(item)));
                case LoadoutCheckMethods.HasSomeItems:
                    return loadouts.Any(loadout => loadout.Items.Any(item => ply.Items.Select(itm => itm.Type).Contains(item)));
            }

            return false;
        }

        public void GiveLoadout(List<Loadout> loadouts, LoadoutFlags flags = LoadoutFlags.None)
        {
            foreach (Loadout loadout1 in loadouts.Where(x => x.Chance <= 0))
                loadout1.Chance = 1;

            ply.GiveLoadout(PickWeightedRandom(loadouts, x => x.Chance), flags);
        }

        public void GiveLoadout(Loadout loadout, LoadoutFlags flags = LoadoutFlags.None)
        {
            RoleSpawnFlags respawnFlags = RoleSpawnFlags.None;
            if (loadout.Roles is not null && loadout.Roles.Count > 0 && !flags.HasFlag(LoadoutFlags.IgnoreRole))
            {
                if (flags.HasFlag(LoadoutFlags.UseDefaultSpawnPoint))
                    respawnFlags |= RoleSpawnFlags.UseSpawnpoint;
                if (flags.HasFlag(LoadoutFlags.DontClearDefaultItems))
                    respawnFlags |= RoleSpawnFlags.AssignInventory;

                RoleTypeId role = PickWeightedRandom([.. loadout.Roles], x => x.Value).Key;

                if (AutoEvent.Singleton.Config.IgnoredRoles.Contains(role))
                {
                    LogManager.Warn("AutoEvent is trying to set a player to a role that is apart of IgnoreRoles. This is probably an error. The plugin will instead set players to the lobby role to prevent issues.");
                    role = AutoEvent.Singleton.Config.LobbyRole;
                }

                ply.SetRole(role, flags: respawnFlags);
            }

            if (!flags.HasFlag(LoadoutFlags.DontClearDefaultItems)) ply.ClearInventory();

            if (loadout.Items is not null && loadout.Items.Count > 0 && !flags.HasFlag(LoadoutFlags.IgnoreItems))
                foreach (ItemType item in loadout.Items)
                {
                    if (flags.HasFlag(LoadoutFlags.IgnoreWeapons) && item.ToString().Contains("Gun"))
                        continue;

                    ply.AddItem(item);
                }

            AmmoMode ammoMode = loadout.InfiniteAmmo;
            if (flags.HasFlag(LoadoutFlags.ForceEndlessClip))
                ammoMode = AmmoMode.NoReloadInfiniteAmmo;
            else if (flags.HasFlag(LoadoutFlags.ForceInfiniteAmmo))
                ammoMode = AmmoMode.InfiniteAmmo;
            else if (flags.HasFlag(LoadoutFlags.IgnoreInfiniteAmmo))
                ammoMode = AmmoMode.None;
            if (ammoMode != AmmoMode.None) ply.GiveInfiniteAmmo(ammoMode);
            if (loadout.Health != 0 && !flags.HasFlag(LoadoutFlags.IgnoreHealth))
                ply.Health = loadout.Health;
            if (loadout.Health == -1 && !flags.HasFlag(LoadoutFlags.IgnoreGodMode)) ply.IsGodModeEnabled = true;

            if (loadout.ArtificialHealth is not null && loadout.ArtificialHealth.MaxAmount > 0 && !flags.HasFlag(LoadoutFlags.IgnoreAhp)) loadout.ArtificialHealth.ApplyToPlayer(ply);

            if (!flags.HasFlag(LoadoutFlags.IgnoreStamina) && loadout.Stamina != 0)
            {
                ply.StaminaRemaining = loadout.Stamina;
            }
            else
            {
                if (!InfinityStaminaList.Contains(ply.NetworkId))
                    InfinityStaminaList.Add(ply.NetworkId);
            }

            if (loadout.Size != Vector3.one && !flags.HasFlag(LoadoutFlags.IgnoreSize)) ply.Scale = loadout.Size;

            if (loadout.Effects is null || loadout.Effects.Count <= 0 || flags.HasFlag(LoadoutFlags.IgnoreEffects)) return;
            foreach (EffectData effect in loadout.Effects)
            {
                if (!ply.TryGetEffect(effect.Type, out StatusEffectBase customEffect)) continue;
                customEffect.Intensity = effect.Intensity;
                customEffect.Duration = effect.Duration;
            }
        }

        public void GiveInfiniteAmmo(AmmoMode ammoMode)
        {
            LogManager.Debug($"Setting infinite ammo mode for player {ply.Nickname} ({ply.NetworkId}) to {ammoMode}");
            if (ammoMode == AmmoMode.None)
                InfiniteAmmoList.Remove(ply.NetworkId);
            else
                InfiniteAmmoList[ply.NetworkId] = ammoMode;
        }

        public void Broadcast(string text, ushort time = 3)
        {
            ply.SendBroadcast(text, time, global::Broadcast.BroadcastFlags.Normal, true);
        }
    }

    extension(IAudioHandle handle)
    {
        public void PauseAudio()
        {
            if (handle is null)
            {
                LogManager.Debug("[PauseAudio] The audio handle is null");
                return;
            }

            handle.IsPaused = true;
        }

        public void ResumeAudio()
        {
            if (handle is null)
            {
                LogManager.Debug("[ResumeAudio] The audio handle is null");
                return;
            }

            handle.IsPaused = false;
        }

        public void StopAudio()
        {
            if (handle is null)
            {
                LogManager.Debug("[StopAudio] The audio handle is null");
                return;
            }

            handle.Stop();
        }
    }

    extension(InvisibleInteractableToy toy)
    {
        private ulong Key(uint playerNetId)
        {
            return ((ulong)toy.netIdentity.netId << 32) | playerNetId;
        }

        public void SetInteractableToy(Player player, float duration)
        {
            if (toy == null || player == null) return;
            InteractableToys[toy.Key(player.NetworkId)] = duration;
        }

        public bool TryGetInteractableToy(ReferenceHub hub, out float duration)
        {
            duration = 0;
            if (toy == null || hub == null) return false;
            return InteractableToys.TryGetValue(toy.Key(hub.networkIdentity.netId), out duration);
        }

        public void ClearInteractableToy()
        {
            if (toy == null) return;
            uint toyId = toy.netIdentity.netId;
            foreach (ulong k in InteractableToys.Keys.Where(k => k >> 32 == toyId))
                InteractableToys.TryRemove(k, out _);
        }
    }
}