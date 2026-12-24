using System;
using System.Collections.Generic;
using System.Linq;
using AdminToys;
using AutoEvent.API;
using AutoEvent.ApiFeatures;
using AutoEvent.Games.AmongUs.Features;
using AutoEvent.Integrations.MapEditor;
using CustomPlayerEffects;
using InventorySystem.Items;
using InventorySystem.Items.Scp1509;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Features.Wrappers;
using LabApiExtensions.FakeExtension;
using MEC;
using Mirror;
using MER.Features.Extensions;
using MER.Features.Objects;
using MER.Features.Serializable.Schematics;
using UnityEngine;
using PrimitiveObjectToy = AdminToys.PrimitiveObjectToy;

namespace AutoEvent.Games.AmongUs;

public class EventHandler(Plugin plugin)
{
    internal static bool TryParseToyName(string fullName, out string room, out string task, out bool isTask, out bool isSabotage, out bool isTeleport)
    {
        room = null;
        task = null;
        isTask = false;
        isSabotage = false;
        isTeleport = false;
        if (string.IsNullOrEmpty(fullName)) return false;
        string[] parts = fullName.Split('_');
        if (parts.Length < 2) return false;
        if (parts[0] != "Task" && parts[0] != "Sabotage" && parts[0] != "Teleport") return false;
        isSabotage = parts[0] == "Sabotage";
        isTeleport = parts[0] == "Teleport";
        isTask = parts[0] == "Task";
        room = parts[1];
        if (parts.Length < 3) return true;
        task = parts[2];
        return true;
    }

    public void OnPlayerSearchingToy(PlayerSearchingToyEventArgs ev)
    {
        string name = ev.Interactable.GameObject.name;
        LogManager.Debug($"[OnPlayerSearchedToy] Player='{ev.Player.Nickname}' interacted with '{name}'");

        if (!TryParseToyName(name, out string room, out string tName, out bool isTask, out bool isSabotage, out bool isTeleport))
        {
            LogManager.Debug("[OnPlayerSearchedToy] Name parse failed");
            return;
        }

        LogManager.Debug($"[OnPlayerSearchingToy] Parsed room='{room}' taskName='{tName ?? "null"}' isSabotage='{isSabotage}' isTask='{isTask}' isTeleport='{isTeleport}'");

        if (isSabotage && plugin.CurrentSabotage == null)
        {
            ev.IsAllowed = false;
            return;
        }

        if (!isTask) return;

        if (!TaskManager.TryGet(ev.Player, out TaskManager tm))
        {
            ev.IsAllowed = false;
            return;
        }

        bool hasMainTask = tm.Tasks.Any(t => (string.IsNullOrEmpty(tName) || t.Name.ToString() == tName) && t.RoomName.ToString() == room && !t.IsDone);

        bool hasStageTask = TaskManager.GetPlayerStageTasks(ev.Player).Any(st => (string.IsNullOrEmpty(tName) || st.Name.ToString() == tName) && st.RoomName.ToString() == room && !st.IsDone);

        if (!hasMainTask && !hasStageTask)
            ev.IsAllowed = false;
    }

    public void OnPlayerSearchedToy(PlayerSearchedToyEventArgs ev)
    {
        string name = ev.Interactable.GameObject.name;
        LogManager.Debug($"[OnPlayerSearchedToy] Player='{ev.Player.Nickname}' interacted with '{name}'");

        if (!TryParseToyName(name, out string room, out string tName, out bool isTask, out bool isSabotage, out bool isTeleport))
        {
            LogManager.Debug("[OnPlayerSearchedToy] Name parse failed");
            return;
        }

        LogManager.Debug($"[OnPlayerSearchedToy] Parsed room='{room}' taskName='{tName ?? "null"}' isSabotage='{isSabotage}' isTask='{isTask}' isTeleport='{isTeleport}'");

        if (isSabotage)
            switch (room)
            {
                case "Lights":
                    foreach (Player crewmate in plugin.Crewmates) crewmate.GetEffect<FogControl>()!.Intensity = 2;
                    plugin.CurrentSabotage?.Deactivate(plugin);
                    return;
                default:
                    LogManager.Debug($"[OnPlayerSearchedToy] {room} sabotage resolved.");
                    plugin.CurrentSabotage?.Deactivate(plugin);
                    return;
            }

        if (!isTask)
        {
            LogManager.Debug("[OnPlayerSearchedToy] Not a task, exiting.");
            return;
        }

        if (!TaskManager.TryGet(ev.Player, out TaskManager taskManager))
        {
            LogManager.Debug("[OnPlayerSearchedToy] TaskManager not found for player");
            return;
        }

        IEnumerable<string> regularTasks = taskManager.Tasks.Select(t => $"{t.Name} (Room: {t.RoomName}, isDone: {t.IsDone}, isVisual: {t.IsVisual})");
        IEnumerable<string> stageTasks = TaskManager.GetPlayerStageTasks(ev.Player, true).Select(st => $"{st.Name} (Room: {st.RoomName}, isDone: {st.IsDone}, Stage)");
        LogManager.Debug("Player tasks: " + string.Join("\n", regularTasks.Concat(stageTasks)));

        Task task = taskManager.Tasks.FirstOrDefault(t => (string.IsNullOrEmpty(tName) || t.Name.ToString() == tName) && t.RoomName.ToString() == room && !t.IsDone);

        if (task is not null)
        {
            LogManager.Debug($"[OnPlayerSearchedToy] Found regular task '{task.Name}' in '{task.RoomName}' (isDone={task.IsDone}, isVisual={task.IsVisual})");
            task.IsDone = true;
            if (task.IsVisual)
            {
                Animator animator = ev.Interactable.Parent?.GetComponent<Animator>();
                if (animator != null)
                    animator.Play($"{task.Name}Task");
            }

            if (task.StageTasks is { Count: > 0 } && plugin.TaskToyList != null)
                foreach (StageTask st in task.StageTasks)
                foreach (InvisibleInteractableToy stageToy in plugin.TaskToyList)
                {
                    if (!TryParseToyName(stageToy.name, out string stRoom, out string stName, out bool stIsTask, out _, out _))
                        continue;
                    if (!stIsTask) continue;
                    if ((!string.IsNullOrEmpty(stName) && st.Name.ToString() != stName) || st.RoomName.ToString() != stRoom)
                        continue;
                    LogManager.Debug($"[OnPlayerSearchedToy] Unlocking stage toy '{stageToy.name}' for player '{ev.Player.Nickname}'");
                    stageToy.SetFakeIsLocked(ev.Player, false);
                }

            LogManager.Debug("[OnPlayerSearchedToy] Marked task done. Searching for next regular task...");
            Task nextTask = taskManager.Tasks.FirstOrDefault(t => (string.IsNullOrEmpty(tName) || t.Name.ToString() == tName) && t.RoomName.ToString() == room && !t.IsDone);
            if (nextTask is not null)
            {
                LogManager.Debug($"[OnPlayerSearchedToy] Next regular task '{nextTask.Name}' found. Setting interactable.");
                ev.Interactable.Base.SetFakeInteractionDuration(ev.Player, TaskManager.GetLength(task));
                ev.Interactable.Base.SetInteractableToy(ev.Player, TaskManager.GetLength(task));
            }
            else
            {
                LogManager.Debug("[OnPlayerSearchedToy] No more regular tasks for this room/name.");
                ev.Interactable.Base.SetFakeIsLocked(ev.Player, true);
            }

            return;
        }

        LogManager.Debug("[OnPlayerSearchedToy] No regular task matched. Checking stage tasks...");
        StageTask stageTask = TaskManager.GetPlayerStageTasks(ev.Player).FirstOrDefault(st => (string.IsNullOrEmpty(tName) || st.Name.ToString() == tName) && st.RoomName.ToString() == room && !st.IsDone);

        if (stageTask is null)
        {
            LogManager.Debug("[OnPlayerSearchedToy] No stage task found.");
            return;
        }

        LogManager.Debug($"[OnPlayerSearchedToy] Found stage task '{stageTask.Name}' in '{stageTask.RoomName}' (isDone={stageTask.IsDone})");

        stageTask.IsDone = true;
        LogManager.Debug("[OnPlayerSearchedToy] Marked stage task done.");

        StageTask nextStageTask = TaskManager.GetPlayerStageTasks(ev.Player).FirstOrDefault(st => (string.IsNullOrEmpty(tName) || st.Name.ToString() == tName) && st.RoomName.ToString() == room && !st.IsDone);

        if (nextStageTask is not null)
        {
            LogManager.Debug($"[OnPlayerSearchedToy] Next stage task '{nextStageTask.Name}' found. Setting interactable.");
            ev.Interactable.Base.SetFakeInteractionDuration(ev.Player, TaskManager.GetLength(nextStageTask));
            ev.Interactable.Base.SetInteractableToy(ev.Player, TaskManager.GetLength(nextStageTask));
        }
        else
        {
            LogManager.Debug("[OnPlayerSearchedToy] No further stage tasks.");
        }

        bool hasMoreRegularTasks = taskManager.Tasks.Any(t => (string.IsNullOrEmpty(tName) || t.Name.ToString() == tName) && t.RoomName.ToString() == room && !t.IsDone);
        bool hasMoreStageTasks = TaskManager.GetPlayerStageTasks(ev.Player, true).Any(st => (string.IsNullOrEmpty(tName) || st.Name.ToString() == tName) && st.RoomName.ToString() == room && !st.IsDone);
        if (hasMoreRegularTasks || hasMoreStageTasks) return;
        LogManager.Debug("[OnPlayerSearchedToy] No more tasks (regular or stage) for this interactable. Locking it.");
        ev.Interactable.Base.SetFakeIsLocked(ev.Player, true);
    }

    internal void OnPlayerChangingItem(PlayerChangingItemEventArgs ev)
    {
        if (Plugin.Instance.MeetingCalled)
        {
            if (plugin.VotingPhase)
                return;
            if (ev.NewItem == null || ev.NewItem.Type == ItemType.Radio)
                return;
            ev.IsAllowed = false;
            return;
        }

        if (!plugin.KillCooldowns.TryGetValue(ev.Player, out DateTime time)) return;
        if (time <= DateTime.UtcNow) return;
        ev.Player.SendHint(plugin.Translation.KillCooldown.Replace("{time}", (time - DateTime.UtcNow).Seconds.ToString()));
    }

    internal void OnPlayerHurting(PlayerHurtingEventArgs ev)
    {
        if (ev.Attacker == null) return;
        if (ev.DamageHandler is not Scp1509DamageHandler) return;
        ev.IsAllowed = false;
        if (plugin.KillCooldowns.TryGetValue(ev.Attacker, out DateTime time) && time > DateTime.UtcNow)
        {
            ev.IsAllowed = false;
            ev.Attacker.SendHint(plugin.Translation.KillCooldown.Replace("{time}", (time - DateTime.UtcNow).Seconds.ToString()));
            return;
        }

        if (plugin.Impostors.Contains(ev.Player)) return;
        if (!plugin.Impostors.Contains(ev.Attacker)) return;

        if (plugin.PlayerSkins.TryGetValue(ev.Player.NetworkId, out GameObject skin) && skin != null)
        {
            SchematicObject deathSkin = ProjectMerIntegration.LoadSchematic(new SerializableSchematic
            {
                SchematicName = "DeathSkin",
                Position = ev.Player.Position,
                Rotation = ev.Player.Rotation.eulerAngles + new Vector3(0, -90, 0)
            });

            foreach (AdminToyBase obj in deathSkin.AdminToyBases)
            {
                if (obj.name == "Bones") continue;
                if (!obj.TryGetComponent(out PrimitiveObjectToy toy)) continue;
                if (!plugin.PlayerColors.TryGetValue(ev.Player.NetworkId, out string color)) continue;
                toy.NetworkMaterialColor = color.GetColorFromString();
            }

            NetworkServer.Destroy(skin);
            plugin.PlayerSkins[ev.Player.NetworkId] = deathSkin.gameObject;
        }

        if (plugin.Crewmates.Contains(ev.Player))
            plugin.Crewmates.Remove(ev.Player);

        if (plugin.Impostors.Contains(ev.Player))
            plugin.Impostors.Remove(ev.Player);

        ev.Player.Kill(plugin.Translation.KilledByImpostor);
        TaskManager.ClearForPlayers([ev.Player]);
        plugin.KillCooldowns[ev.Attacker] = DateTime.UtcNow.AddSeconds(plugin.Config.KillCooldown);

        Player attacker = ev.Attacker;
        attacker.RemoveItem(ItemType.SCP1509);
        Timing.CallDelayed(plugin.Config.KillCooldown, () =>
        {
            if (!attacker.IsAlive || !plugin.Impostors.Contains(attacker)) return;
            if (Plugin.Instance.MeetingCalled) return;
            if (attacker.Items.All(i => i.Type != ItemType.SCP1509))
                attacker.AddItem(ItemType.SCP1509);
        });
    }

    internal void OnPlayerInteractedToy(PlayerInteractedToyEventArgs ev)
    {
        if (ev?.Interactable == null || ev.Interactable.GameObject == null)
        {
            LogManager.Debug("OnPlayerInteractedToy called with null Interactable or GameObject");
            return;
        }

        LogManager.Debug("Interacted with toy: " + ev.Interactable.GameObject.name);
        if (ev.Interactable.GameObject.name.StartsWith("Vent") && plugin.Impostors.Contains(ev.Player))
        {
            Transform parent = ev.Interactable.Parent?.parent.parent;
            if (parent is null) return;
            if (!parent.gameObject.TryGetComponent(out Animator animator)) return;

            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            if (!state.IsName("Vent_Idle")) return;

            bool vented = plugin.VentedPlayers.Contains(ev.Player);
            animator.Play(vented ? "Vent_Exit" : "Vent_Enter");

            if (vented)
            {
                plugin.VentedPlayers.Remove(ev.Player);
                ev.Player.DisableEffect<Lightweight>();
            }
            else
            {
                plugin.VentedPlayers.Add(ev.Player);
                ev.Player.EnableEffect<Lightweight>(100);
            }

            LogManager.Debug("PlayerPos_" + (vented ? "Exit" : "Enter"));
            Transform posTf = parent.Find("PlayerPos_" + (vented ? "Exit" : "Enter"));
            LogManager.Debug(posTf?.name ?? "null");
            if (posTf == null) return;

            ev.Player.DisableEffect<Ensnared>();
            Timing.KillCoroutines(ev.Player.NetworkId.ToString());
            Timing.RunCoroutine(VentCoroutine(ev.Player, animator, posTf.gameObject), ev.Player.NetworkId.ToString());
            return;
        }

        if (ev.Interactable.GameObject.name.StartsWith("Meeting"))
        {
            if (Plugin.Instance.MeetingCalled) return;

            // Only living participants may call a meeting; otherwise a late joiner
            // could set MeetingCalled without a voting phase ever starting.
            if (!plugin.Impostors.Contains(ev.Player) && !plugin.Crewmates.Contains(ev.Player)) return;

            if (plugin.CurrentSabotage is { EnabledMeetings: false })
            {
                ev.Player.SendHint(plugin.Translation.CannotCallMeetingDuringSabotage);
                return;
            }

            if (plugin.PlayerMeetings.TryGetValue(ev.Player, out int meetings) && meetings >= plugin.Config.EmergencyMeetings)
            {
                ev.Player.SendHint(plugin.Translation.EmergencyMeetingsReached);
                return;
            }

            if (plugin.MeetingCooldown > 0)
            {
                ev.Player.SendHint(plugin.Translation.MeetingCooldown.Replace("{time}", plugin.MeetingCooldown.ToString()));
                return;
            }

            plugin.PlayerMeetings[ev.Player] = meetings + 1;

            if (!plugin.PlayerColors.TryGetValue(ev.Player.NetworkId, out string color))
                color = "#FFFFFF";
            plugin.StartMeeting(plugin.Translation.MeetingCalled.Replace("{player}", $"<color={color}>{ev.Player.Nickname} {Plugin.GetColorTypeByHex(color)}</color>"), ev.Player);
        }

        if (ev.Interactable.GameObject.name == "ReportBody")
        {
            LogManager.Debug("ReportBody interacted");
            if (!plugin.PlayerSkins.ContainsValue(ev.Interactable.Parent?.parent.gameObject)) return;
            LogManager.Debug("Reported body is a player skin");
            if (!plugin.Impostors.Contains(ev.Player) && !plugin.Crewmates.Contains(ev.Player)) return;
            LogManager.Debug("Reporter is a valid player");
            uint playerId = plugin.PlayerSkins.First(x => x.Value == ev.Interactable.Parent?.parent.gameObject).Key;
            Player deadPlayer = Player.Get(playerId);
            if (deadPlayer is null) return;
            LogManager.Debug("Reported PlayerId: " + deadPlayer.Nickname);

            if (!plugin.PlayerColors.TryGetValue(deadPlayer.NetworkId, out string color)) return;
            if (!plugin.PlayerColors.TryGetValue(ev.Player.NetworkId, out string reportedColor)) return;
            if (Plugin.Instance.MeetingCalled) return;

            plugin.StartMeeting(plugin.Translation.DeathBodyReported.Replace("{deadPlayer}", $"<color={color}>{deadPlayer.Nickname} {Plugin.GetColorTypeByHex(color)}</color>").Replace("{reportedPlayer}", $"<color={reportedColor}>{ev.Player.Nickname} {Plugin.GetColorTypeByHex(reportedColor)}</color>"), ev.Player);
        }

        if (ev.Interactable.GameObject.name.StartsWith("Teleport") && plugin.Impostors.Contains(ev.Player))
        {
            string room = ev.Interactable.GameObject.name.Split('_')[1];
            if (plugin.TeleportOutList.TryGetValue(room, out Vector3 position))
            {
                ev.Player.Position = position;
                LogManager.Debug($"[OnPlayerSearchedToy] Teleported player to '{room}' at position {position}.");
            }
            else
            {
                LogManager.Debug($"[OnPlayerSearchedToy] Teleport position for room '{room}' not found.");
            }
        }
    }


    private static IEnumerator<float> VentCoroutine(Player player, Animator animator, GameObject playerPos)
    {
        yield return Timing.WaitForSeconds(0.05f);
        player.EnableEffect<Ensnared>();

        AnimatorClipInfo[] clips = animator.GetCurrentAnimatorClipInfo(0);
        if (clips.Length == 0)
        {
            player.DisableEffect<Ensnared>();
            yield break;
        }

        string initialClipName = clips[0].clip.name;

        while (true)
        {
            yield return Timing.WaitForOneFrame;
            AnimatorClipInfo[] clipInfo = animator.GetCurrentAnimatorClipInfo(0);
            if (clipInfo.Length == 0 || clipInfo[0].clip.name != initialClipName)
            {
                player.DisableEffect<Ensnared>();
                yield break;
            }

            player.Position = playerPos.transform.position;
        }
    }

    public void OnPlayerLeft(PlayerLeftEventArgs ev)
    {
        if (plugin.Crewmates.Contains(ev.Player))
            plugin.Crewmates.Remove(ev.Player);

        if (plugin.Muted.Contains(ev.Player))
        {
            ev.Player.Unmute(true);
            plugin.Muted.Remove(ev.Player);
        }

        if (plugin.Impostors.Contains(ev.Player))
        {
            plugin.Impostors.Remove(ev.Player);
            plugin.KillCooldowns.Remove(ev.Player);
            plugin.VentedPlayers.Remove(ev.Player);
        }

        TaskManager.ClearForPlayers([ev.Player]);
        if (plugin.PlayerSkins.TryGetValue(ev.Player.NetworkId, out GameObject skin))
            NetworkServer.Destroy(skin);
        plugin.PlayerSkins.Remove(ev.Player.NetworkId);
    }
}