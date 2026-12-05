using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppFishNet;
using Il2CppFishNet.Connection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppScheduleOne.Networking;
using Il2CppScheduleOne.Persistence;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppSteamworks;
using UnityEngine;

namespace KKChat;

internal sealed class Network
{
    // Separate from the game's sockets and other mods' default P2P channel.
    const int Channel = 0x4B4B;
    const ulong OfflineHost = 1;
    const string LobbyKey = "kkchat.protocol";
    sealed class Peer
    {
        internal Person Identity;
        internal NetworkConnection Connection;
        internal Guid Nonce;
        internal double LastHello = double.NegativeInfinity;
        internal double NextOffer;
    }
    readonly Dictionary<ulong, Peer> peers = new();
    internal Replica View { get; private set; } = new();
    internal Authority Host { get; private set; }
    internal Person LocalPerson => peers.TryGetValue(localId, out var peer) ? peer.Identity : null;
    internal bool Ready => View.Session != Guid.Empty && Loaded && Player.Local && Player.Local.PlayerLoaded;
    internal static bool Loaded => LoadManager.InstanceExists && LoadManager.Instance.IsGameLoaded && !LoadManager.Instance.IsLoading;
    Guid nonce;
    ulong localId, hostId;
    ulong advertisedLobby;
    IntPtr localConnection;
    string save;
    bool steam, incompatible;
    double nextRoster, nextHello;
    uint nextRequest;
    internal uint Pending { get; private set; }
    internal bool Accepted { get; private set; }
    internal double CooldownUntil { get; private set; }
    double pendingSince;
    static double Now => Time.realtimeSinceStartupAsDouble;
    internal static bool Auth(NetworkConnection c) => c != null && c.IsValid && c.IsActive && c.Authenticated;
    internal Person ActorFor(NetworkConnection connection)
    {
        if (Host == null || !Auth(connection)) return null;
        foreach (var peer in peers.Values)
            if (peer.Connection.Pointer == connection.Pointer) return peer.Identity;
        return null;
    }

    internal void Tick()
    {
        if (Pending != 0 && Now - pendingSince >= 15) Pending = 0;
        if (!Loaded || !Player.Local || !Player.Local.PlayerLoaded || !InstanceFinder.IsClient)
        {
            // A temporary scene teardown can remove the player/HUD before the connection stops.
            if (nonce != Guid.Empty && (!InstanceFinder.IsClient || !LoadManager.InstanceExists)) Reset();
            return;
        }
        var connection = InstanceFinder.ClientManager.Connection;
        if (!Auth(connection)) { Reset(); return; }
        string path = LoadManager.Instance.LoadedGameFolderPath;
        if (nonce == Guid.Empty || localConnection != connection.Pointer || path != save || (Host != null) != InstanceFinder.IsServer)
        {
            Reset();
            save = path;
            localConnection = connection.Pointer;
            nonce = Guid.NewGuid();
            steam = Il2Cpp.SteamManager.Initialized;
            localId = steam ? SteamUser.GetSteamID().m_SteamID : OfflineHost;
            if (InstanceFinder.IsServer)
            {
                Host = new(Settings.History, Settings.Length, Settings.Burst, Settings.Window);
                View.Install(Host.Snapshot());
                Host.Published += Broadcast;
            }
            Mod.Trace("Started " + (Host != null ? "host" : "client") + " session.");
        }
        ulong lobby = steam && Lobby.InstanceExists ? Lobby.Instance.LobbyID : 0;
        if (lobby != 0 && lobby != advertisedLobby)
        {
            SteamMatchmaking.SetLobbyMemberData(new CSteamID(lobby), LobbyKey, $"{Wire.Version}/{nonce:N}");
            advertisedLobby = lobby;
        }
        if (Host != null && Now >= nextRoster)
        {
            nextRoster = Now + .4;
            RefreshRoster();
        }
        if (!steam) return;
        if (Host == null)
        {
            if (!Lobby.InstanceExists || !Lobby.Instance.IsInLobby) return;
            // The lobby owner and the connection endpoint must identify the same Steam host.
            ulong owner = SteamMatchmaking.GetLobbyOwner(new CSteamID(Lobby.Instance.LobbyID)).m_SteamID;
            if (owner == 0 || !ulong.TryParse(Lobby.Instance.GetSessionConnectionIdentifier(), out var endpoint) || endpoint != owner) return;
            hostId = owner;
            if (View.Session == Guid.Empty && !incompatible && Now >= nextHello)
            {
                nextHello = Now + 3;
                var hostAdvert = SteamMatchmaking.GetLobbyMemberData(new CSteamID(lobby), new CSteamID(owner), LobbyKey);
                if (string.IsNullOrEmpty(hostAdvert)) return;
                Send(owner, new(Kind.Hello, nonce));
            }
        }
        Drain();
    }

    void RefreshRoster()
    {
        var present = new HashSet<ulong>();
        var list = Player.PlayerList;
        for (int i = 0; list != null && i < list.Count; i++)
        {
            var p = list[i];
            if (!p || !p.PlayerLoaded || string.IsNullOrWhiteSpace(p.PlayerName)) continue;
            var conn = p.Owner;
            if (!Auth(conn)) continue;
            ulong id;
            if (p.Pointer == Player.Local.Pointer) id = localId;
            else if (!steam || !ulong.TryParse(conn.GetAddress(), out id) || id == 0 || id == localId) continue;
            present.Add(id);
            if (peers.TryGetValue(id, out var old) && old.Connection.Pointer == conn.Pointer)
            {
                Offer(id, old);
                continue;
            }
            if (old != null) Leave(id);
            var identity = Host.Identify(id, p.PlayerName);
            peers[id] = new() { Identity = identity, Connection = conn };
            View.People[id] = identity;
            foreach (var (recipient, peer) in peers)
                if (peer.Nonce != Guid.Empty) Send(recipient, new(Kind.Identity, peer.Nonce, Host.Id, Person: identity));
            Offer(id, peers[id]);
            if (Settings.Joins) Host.Activity(identity, "joined the session.");
        }
        foreach (ulong id in peers.Keys.Where(id => !present.Contains(id)).ToArray()) Leave(id);
    }

    // Sending on both ends implicitly accepts Steam's legacy P2P session. A lobby
    // member advert is only discovery. Every incoming submission still requires a FishNet owner.
    void Offer(ulong id, Peer peer)
    {
        if (!steam || advertisedLobby == 0 || id == localId || peer.Nonce != Guid.Empty || Now < peer.NextOffer) return;
        peer.NextOffer = Now + 3;
        string advert = SteamMatchmaking.GetLobbyMemberData(new CSteamID(advertisedLobby), new CSteamID(id), LobbyKey);
        string[] parts = advert?.Split('/');
        if (parts?.Length != 2 || !Guid.TryParseExact(parts[1], "N", out var targetNonce)) return;
        var kind = parts[0] == Wire.Version.ToString() ? Kind.Offer : Kind.Incompatible;
        Send(id, new(kind, targetNonce, Host.Id));
    }

    void Leave(ulong id)
    {
        var peer = peers[id];
        peers.Remove(id);
        if (steam && id != localId) SteamNetworking.CloseP2PChannelWithUser(new CSteamID(id), Channel);
        if (Settings.Leaves) Host.Activity(peer.Identity, "left the session.");
    }

    internal bool Submit(string text)
    {
        if (!Ready || Pending != 0 || Now < CooldownUntil || Rules.Clean(text, View.TextLimit) is not string clean) return false;
        if (Host != null)
        {
            if (LocalPerson == null || !Auth(peers[localId].Connection)) return false;
            bool sent = Host.Submit(LocalPerson, clean, Now, out int retryMs);
            if (retryMs > 0) CooldownUntil = Now + retryMs / 1000d;
            return sent;
        }
        if (++nextRequest == 0) nextRequest++;
        if (hostId == 0 || !Send(hostId, new(Kind.Submit, nonce, View.Session, clean, Request: nextRequest))) return false;
        Pending = nextRequest;
        pendingSince = Now;
        Accepted = false;
        return true;
    }

    void Broadcast(Message m)
    {
        View.Receive(Host.Id, m, Now);
        foreach (var (id, peer) in peers)
            if (peer.Nonce != Guid.Empty && Auth(peer.Connection))
                if (!Send(id, new(Kind.Live, peer.Nonce, Host.Id, Message: m))) peer.Nonce = Guid.Empty;
    }

    static bool Send(ulong id, Packet packet)
    {
        byte[] bytes = Wire.Write(packet);
        bool sent = SteamNetworking.SendP2PPacket(new CSteamID(id), bytes, (uint)bytes.Length,
            EP2PSend.k_EP2PSendReliable, Channel);
        if (!sent) Mod.Trace("Steam declined a " + packet.Kind + " packet.");
        return sent;
    }

    void Drain()
    {
        for (int i = 0; i < 32 && SteamNetworking.IsP2PPacketAvailable(out uint size, Channel); i++)
        {
            int max = Host == null ? Wire.Maximum : Wire.MaxRequest;
            // ReadP2PPacket discards excess bytes if the destination is smaller than the packet.
            uint capacity = Math.Clamp(size, 1u, (uint)max);
            var buffer = new Il2CppStructArray<byte>((int)capacity);
            if (!SteamNetworking.ReadP2PPacket(buffer, capacity, out uint length, out var from, Channel)) break;
            if (size > max || length != size || size == 0) continue;
            ulong id = from.m_SteamID;
            if (Host != null)
            {
                if (!peers.TryGetValue(id, out var peer) || id == localId || !Auth(peer.Connection) ||
                    !InstanceFinder.ServerManager.Clients.TryGetValue(peer.Connection.ClientId, out var current) ||
                    current.Pointer != peer.Connection.Pointer) continue;
                var packet = Wire.Read(buffer, true);
                if (packet == null) continue;
                if (packet.Kind is Kind.Hello or Kind.Incompatible)
                {
                    if (Now - peer.LastHello < 2) continue;
                    peer.LastHello = Now;
                    if (packet.Kind == Kind.Incompatible) { Send(id, new(Kind.Incompatible, packet.Nonce)); continue; }
                    // Register live delivery only after enqueueing the snapshot, in the same main-thread callback.
                    if (Send(id, new(Kind.Snapshot, packet.Nonce, Host.Id, Snapshot: Host.Snapshot()))) peer.Nonce = packet.Nonce;
                }
                else if (packet.Kind == Kind.Submit && peer.Nonce == packet.Nonce && packet.Session == Host.Id)
                {
                    bool accepted = Host.Submit(peer.Identity, packet.Text, Now, out int retryMs);
                    Send(id, new(Kind.SendResult, packet.Nonce, Host.Id, Request: packet.Request,
                        RetryMs: accepted ? 0 : retryMs > 0 ? retryMs : -1));
                }
            }
            else if (id == hostId)
            {
                var packet = Wire.Read(buffer, false);
                if (packet == null || packet.Nonce != nonce) continue;
                if (packet.Kind == Kind.Incompatible)
                {
                    if (!incompatible) Mod.Warn("Chat protocol mismatch. Install the same KKChat version as the host.");
                    incompatible = true;
                }
                else if (packet.Kind == Kind.Offer) Send(hostId, new(Kind.Hello, nonce));
                else if (packet.Kind == Kind.Snapshot) View.Install(packet.Snapshot);
                else if (packet.Kind == Kind.SendResult && packet.Session == View.Session && Pending != 0 && packet.Request == Pending)
                {
                    Accepted = packet.RetryMs == 0;
                    if (packet.RetryMs > 0) CooldownUntil = Now + packet.RetryMs / 1000d;
                    Pending = 0;
                }
                else if (packet.Kind == Kind.Identity && packet.Session == View.Session) View.People[packet.Person.Id] = packet.Person;
                else if (packet.Kind == Kind.Live && !View.Receive(packet.Session, packet.Message, Now))
                {
                    View = new();
                    Pending = 0;
                    Accepted = false;
                    CooldownUntil = 0;
                    nonce = Guid.NewGuid();
                    advertisedLobby = 0;
                    nextHello = 0;
                }
            }
        }
    }

    internal void Reset()
    {
        if (nonce == Guid.Empty) return;
        if (steam)
        {
            foreach (ulong id in peers.Keys)
                if (id != localId) SteamNetworking.CloseP2PChannelWithUser(new CSteamID(id), Channel);
            if (hostId != 0) SteamNetworking.CloseP2PChannelWithUser(new CSteamID(hostId), Channel);
        }
        if (Host != null) Host.Published -= Broadcast;
        peers.Clear();
        View = new();
        Host = null;
        nonce = Guid.Empty;
        localConnection = IntPtr.Zero;
        steam = incompatible = false;
        nextHello = nextRoster = 0;
        CooldownUntil = 0;
        Pending = 0;
        Accepted = false;
        advertisedLobby = hostId = localId = 0;
    }
}

