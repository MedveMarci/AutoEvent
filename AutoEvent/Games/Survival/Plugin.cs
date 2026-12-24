using System;
using System.Collections.Generic;
using System.Linq;
using AutoEvent.API;
using AutoEvent.API.Enums;
using AutoEvent.ApiFeatures;
using AutoEvent.Interfaces;
using LabApi.Events.Handlers;
using LabApi.Features.Wrappers;
using MEC;
using UnityEngine;

namespace AutoEvent.Games.Survival;

public class Plugin : Event<Config, Translation>, IEventSound, IEventMap
{
    private TimeSpan _remainingTime;
    private GameObject _teleport;
    private GameObject _teleport1;
    private IAudioHandle _zombieAudio;
    internal Player FirstZombie;
    internal List<GameObject> SpawnList;

    public override string Name { get; set; } = "Zombie Survival";

    public override string Description { get; set; } = "Humans surviving from zombies";

    public override string Author { get; set; } = "RisottoMan";

    public override string CommandName { get; set; } = "zombie2";

    private EventHandler EventHandler { get; set; }

    public override EventFlags EventHandlerSettings { get; set; } = EventFlags.IgnoreRagdoll | EventFlags.IgnoreBulletHole;


    public MapInfo MapInfo { get; set; } = new()
    {
        MapName = "Survival",
        Position = new Vector3(0f, 40f, 0f)
    };

    public SoundInfo SoundInfo { get; set; } = new()
    {
        SoundName = "Survival.ogg",
        Loop = false
    };

    protected override void RegisterEvents()
    {
        EventHandler = new EventHandler(this);
        PlayerEvents.Joined += EventHandler.OnJoined;
        PlayerEvents.Dying += EventHandler.OnDying;
        PlayerEvents.Hurting += EventHandler.OnHurting;
    }

    protected override void UnregisterEvents()
    {
        PlayerEvents.Joined -= EventHandler.OnJoined;
        PlayerEvents.Dying -= EventHandler.OnDying;
        PlayerEvents.Hurting -= EventHandler.OnHurting;

        EventHandler = null;
    }

    protected override void OnStart()
    {
        _remainingTime = new TimeSpan(0, 5, 0);
        Server.FriendlyFire = false;

        SpawnList = [.. MapInfo.Map.AttachedBlocks.Where(x => x.name == "Spawnpoint")];
        foreach (Player player in Player.ReadyList)
        {
            player.GiveLoadout(Config.PlayerLoadouts);
            player.Position = SpawnList.RandomItem().transform.position;
        }
    }

    protected override IEnumerator<float> BroadcastStartCountdown()
    {
        for (float time = 20; time > 0; time--)
        {
            Extensions.ServerBroadcast(Translation.SurvivalBeforeInfection.Replace("{name}", Name).Replace("{time}", $"{time}"), 1);
            yield return Timing.WaitForSeconds(1f);
        }
    }

    protected override void CountdownFinished()
    {
        _zombieAudio = Extensions.PlayAudio("Zombie2.ogg", true);

        List<Player> players = Config.Zombies.GetPlayers();
        foreach (Player player in players)
        {
            LogManager.Debug($"Making player {player.Nickname} a zombie.");
            player.GiveLoadout(Config.ZombieLoadouts);
            Extensions.PlayPlayerAudio(player, Config.ZombieScreams.RandomItem());
            if (Player.ReadyList.Count(r => r.IsSCP) != 1) continue;
            if (FirstZombie is not null)
                continue;

            FirstZombie = player;
        }

        _teleport = MapInfo.Map.AttachedBlocks.First(x => x.name == "Teleport");
        _teleport1 = MapInfo.Map.AttachedBlocks.First(x => x.name == "Teleport1");
    }

    protected override bool IsRoundDone()
    {
        bool a = Player.ReadyList.Any(ply => ply.HasLoadout(Config.PlayerLoadouts));
        bool b = Player.ReadyList.Any(ply => ply.HasLoadout(Config.ZombieLoadouts));
        bool c = EventTime.TotalSeconds < Config.RoundDurationInSeconds;
        return !(a && b && c);
    }

    protected override void ProcessFrame()
    {
        string text = Translation.SurvivalAfterInfection;

        text = text.Replace("{name}", Name);
        text = text.Replace("{humanCount}", Player.ReadyList.Count(r => r.IsHuman).ToString());
        text = text.Replace("{time}", $"{_remainingTime.Minutes:00}:{_remainingTime.Seconds:00}");

        foreach (Player player in Player.ReadyList)
        {
            player.Broadcast(text, 1);

            if (Vector3.Distance(player.Position, _teleport.transform.position) < 1)
                player.Position = _teleport1.transform.position;
        }

        _remainingTime -= TimeSpan.FromSeconds(FrameDelayInSeconds);
    }

    protected override void OnFinished()
    {
        string text;
        string musicName = "HumanWin.ogg";

        SetWinners(Player.ReadyList.Count(r => r.IsHuman) == 0
            ? Player.ReadyList.Where(r => r.IsSCP)
            : Player.ReadyList.Where(r => r.IsHuman));

        if (Player.ReadyList.Count(r => r.IsHuman) == 0)
        {
            text = Translation.SurvivalZombieWin;
            musicName = "ZombieWin.ogg";
        }
        else if (Player.ReadyList.Count(r => r.IsSCP) == 0)
        {
            text = Translation.SurvivalHumanWin;
        }
        else
        {
            text = Translation.SurvivalHumanWinTime;
        }

        StopAudio();
        _zombieAudio?.StopAudio();
        Extensions.PlayAudio(musicName);
        Extensions.ServerBroadcast(text, 10);
    }

    protected override void OnCleanup()
    { }
}