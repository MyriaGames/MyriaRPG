using Microsoft.AspNetCore.SignalR.Client;
using Myria.Lib.Core.Entities.Items;
using Myria.Lib.Core.Models.Dto;
using Myria.Lib.Core.Services;
using Myria.Wpf.Model;

namespace Myria.Wpf.Services
{
    public static class GameHubService
    {
        private static HubConnection? _connection;

        public static bool IsConnected =>
            _connection?.State == HubConnectionState.Connected;

        public static event Action? HubConnected;
        public static event Action? ForceLoggedOut;
        public static event Action<List<string>>? VersionMismatch; // server's currently-allowed client versions
        /// <summary>The online connection is gone for good (first connect failed, or automatic
        /// reconnect gave up) while still logged in online.</summary>
        public static event Action? ConnectionLost;
        /// <summary>True when the last failed connect was refused because this client is outdated (426).</summary>
        public static bool LastFailureWasOutdated { get; private set; }
        public static event Action<string, string, string>? ChatMessageReceived; // sender, message, channel
        public static event Action<string>? CharacterEntered;
        public static event Action<string>? CharacterLeft;
        public static event Action<List<string>>? RoomCharactersReceived;

        // Bystander activity events — a room-mate started/stopped a visible action.
        public static event Action<string>? CharacterGathering;
        public static event Action<string>? CharacterCrafting;
        public static event Action<string>? CharacterUpgrading;
        public static event Action<string>? CharacterInCombat;
        public static event Action<string>? CharacterCombatEnded;

        // Trade events
        public static event Action<string, string>? TradeProposed;      // fromName, tradeId
        public static event Action<string>?         TradeStarted;       // partnerName
        public static event Action<TradeSnapshot>?  TradeUpdated;
        public static event Action? TradeCompleted;
        public static event Action<string>?         TradeCancelled;     // reason

        // Group combat events
        public static event Action<StartGroupCombatResult>? GroupCombatStarted;
        public static event Action<GroupCombatSnapshot>?    GroupCombatUpdated;
        public static event Action<GroupCombatSnapshot>?    GroupCombatFinished;
        public static event Action<int, string>?            CharacterRespawned;   // roomId, roomName

        // PvP events (v0.3) - every participant gets these; each client works out its own side by name.
        public static event Action<PvpSnapshot>? PvpStarted;
        public static event Action<PvpSnapshot>? PvpUpdated;
        public static event Action<PvpSnapshot>? PvpFinished;

        // Shop events
        public static event Action<List<string>>?          RoomShopsReceived;    // owner names, sent on room join
        public static event Action<string>?                ShopOpened;           // ownerName
        public static event Action<string>?                ShopClosed;           // ownerName
        public static event Action<List<ShopListingVm>>?   MyShopUpdated;        // owner's own full storage view
        public static event Action<string, string, int, long, long>? ShopSale;   // buyerName, itemId, qty, totalPaid, fee
        public static event Action<bool, string, string, int, long>? ShopBuyResult; // ok, error, itemId, qty, paid
        public static event Action<string>?                ShopErrorReceived;    // error code

        // Generic server-authoritative character sync - see registration below for what applies it.
        public static event Action<CharacterUpdateDto>?    CharacterUpdated;

        // Party events
        public static event Action<string, string>? PartyInviteReceived;                           // fromUsername, partyId
        public static event Action<string>? PartyLootMasterChanged;                               // loot master's name
        public static event Action<List<string>, string?>? PartyUpdated;                           // members, leaderUsername
        public static event Action? PartyDisbanded;
        public static event Action? KickedFromParty;
        public static event Action<string, int, int, int, int, int>? PartyMemberStatsUpdated;     // username, hp, maxHp, mana, maxMana, level

        public static async Task ConnectAsync()
        {
            if (ServerApiService.Token is null) return;
            if (_connection is not null) await DisconnectAsync();

            // Reload game data without mods before connecting so the client uses
            // the same vanilla data set as the server.
            Myria.Lib.Core.Systems.Mods.ModLoader.ApplyMultiplayerMode(true);

            // Sent as a plain query param (SignalR hub connections can't set custom headers) so
            // GameHub.OnConnectedAsync can reject an incompatible client outright - see the
            // versioning scheme in v0.3.md. Uses the same assembly version UpdateService compares
            // against, so both stay in lockstep automatically.
            var clientVersion = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            _connection = new HubConnectionBuilder()
                .WithUrl($"{ServerApiService.BaseUrl}/hubs/game?clientVersion={clientVersion}", opts =>
                {
                    opts.AccessTokenProvider = () =>
                        Task.FromResult<string?>(ServerApiService.Token);
                    // Trust the same pinned self-signed cert as every other request
                    // (see ServerApiService.CreateHttpMessageHandler) instead of falling back
                    // to default TLS validation, which would reject it outright.
                    opts.HttpMessageHandlerFactory = _ => ServerApiService.CreateHttpMessageHandler();
                    opts.Headers[ServerApiService.ClientVersionHeader] = ServerApiService.ClientVersion;
                })
                .WithAutomaticReconnect()
                .Build();

            _connection.On("ForceLogout", () =>
                Dispatch(() => ForceLoggedOut?.Invoke()));

            _connection.On<List<string>>("VersionMismatch", allowedVersions =>
                Dispatch(() => VersionMismatch?.Invoke(allowedVersions)));

            _connection.On<string, string, string>("ChatMessage", (sender, msg, channel) =>
                Dispatch(() => ChatMessageReceived?.Invoke(sender, msg, channel)));

            _connection.On<string, string>("TradeProposed", (from, tradeId) =>
                Dispatch(() => TradeProposed?.Invoke(from, tradeId)));

            _connection.On<string>("TradeStarted", partnerName =>
                Dispatch(() => TradeStarted?.Invoke(partnerName)));

            _connection.On<TradeSnapshot>("TradeUpdated", snap =>
                Dispatch(() => TradeUpdated?.Invoke(snap)));

            // The server sends "TradeCompleted" without arguments (items and gold arrive through
            // the CharacterUpdated push just before it). A one-argument handler was never bound,
            // so the trade window stayed open after every finished trade.
            _connection.On("TradeCompleted", () =>
                Dispatch(() => TradeCompleted?.Invoke()));

            _connection.On<string>("TradeCancelled", reason =>
                Dispatch(() => TradeCancelled?.Invoke(reason)));

            _connection.On<string>("CharacterEntered", name =>
                Dispatch(() => { _roomCharacters.Add(name); CharacterEntered?.Invoke(name); }));

            _connection.On<string>("CharacterLeft", name =>
                Dispatch(() => { _roomCharacters.Remove(name); CharacterLeft?.Invoke(name); }));

            _connection.On<List<string>>("RoomCharacters", players =>
                Dispatch(() => { _roomCharacters = new HashSet<string>(players, StringComparer.OrdinalIgnoreCase); RoomCharactersReceived?.Invoke(players); }));

            _connection.On<string>("CharacterGathering", name =>
                Dispatch(() => CharacterGathering?.Invoke(name)));

            _connection.On<string>("CharacterCrafting", name =>
                Dispatch(() => CharacterCrafting?.Invoke(name)));

            _connection.On<string>("CharacterUpgrading", name =>
                Dispatch(() => CharacterUpgrading?.Invoke(name)));

            _connection.On<string>("CharacterInCombat", name =>
                Dispatch(() => CharacterInCombat?.Invoke(name)));

            _connection.On<string>("CharacterCombatEnded", name =>
                Dispatch(() => CharacterCombatEnded?.Invoke(name)));

            _connection.On<string, string>("PartyInvite", (from, partyId) =>
                Dispatch(() => PartyInviteReceived?.Invoke(from, partyId)));

            _connection.On<string>("PartyLootMaster", lootMaster =>
                Dispatch(() => PartyLootMasterChanged?.Invoke(lootMaster)));
            _connection.On<List<string>, string?>("PartyUpdated", (members, leader) =>
                Dispatch(() => { PartyMemberNames = members; PartyUpdated?.Invoke(members, leader); }));

            _connection.On("PartyDisbanded", () =>
                Dispatch(() => { PartyMemberNames = new List<string>(); PartyDisbanded?.Invoke(); }));

            _connection.On("KickedFromParty", () =>
                Dispatch(() => KickedFromParty?.Invoke()));

            _connection.On<string, int, int, int, int, int>("PartyMemberStats",
                (user, hp, maxHp, mana, maxMana, level) =>
                    Dispatch(() => PartyMemberStatsUpdated?.Invoke(user, hp, maxHp, mana, maxMana, level)));

            _connection.On<StartGroupCombatResult>("GroupCombatStarted", result =>
                Dispatch(() => GroupCombatStarted?.Invoke(result)));

            _connection.On<GroupCombatSnapshot>("GroupCombatUpdated", snap =>
                Dispatch(() => GroupCombatUpdated?.Invoke(snap)));

            _connection.On<GroupCombatSnapshot>("GroupCombatFinished", snap =>
                Dispatch(() => GroupCombatFinished?.Invoke(snap)));

            _connection.On<PvpSnapshot>("PvpStarted",  snap => Dispatch(() => PvpStarted?.Invoke(snap)));
            _connection.On<PvpSnapshot>("PvpUpdated",  snap => Dispatch(() => PvpUpdated?.Invoke(snap)));
            _connection.On<PvpSnapshot>("PvpFinished", snap => Dispatch(() => PvpFinished?.Invoke(snap)));

            _connection.On<int, string>("CharacterRespawned", (roomId, roomName) =>
                Dispatch(() => CharacterRespawned?.Invoke(roomId, roomName)));

            // ── Guild events ──────────────────────────────────────────────────
            _connection.On<string, string>("GuildMemberOnline",  (n, r)     => Dispatch(() => GuildMemberOnline?.Invoke(n, r)));
            _connection.On<string>        ("GuildMemberOffline", n          => Dispatch(() => GuildMemberOffline?.Invoke(n)));
            _connection.On<string, string>("GuildMemberJoined",  (n, r)     => Dispatch(() => GuildMemberJoined?.Invoke(n, r)));
            _connection.On<string, bool>  ("GuildMemberLeft",    (n, kicked) => Dispatch(() => GuildMemberLeft?.Invoke(n, kicked)));
            _connection.On<string, string>("GuildRankChanged",   (n, r)     => Dispatch(() => GuildRankChanged?.Invoke(n, r)));
            _connection.On<string, string>("GuildLeaderChanged", (o, nu)    => Dispatch(() => GuildLeaderChanged?.Invoke(o, nu)));
            _connection.On<string>        ("GuildRookieAdded",   n          => Dispatch(() => GuildRookieAdded?.Invoke(n)));
            _connection.On              ("GuildDisbanded",                () => Dispatch(() => GuildDisbanded?.Invoke()));
            _connection.On              ("GuildLeft",                     () => Dispatch(() => GuildLeft?.Invoke()));
            _connection.On              ("GuildKicked",                   () => Dispatch(() => GuildKicked?.Invoke()));
            _connection.On<int, int, string?, string?, bool>("GuildInviteReceived",
                (iid, gid, gn, gt, rk) => Dispatch(() => GuildInviteReceived?.Invoke(iid, gid, gn, gt, rk)));
            _connection.On<string>("GuildError", msg => Dispatch(() => GuildError?.Invoke(msg)));

            _connection.On<List<string>>("RoomShops", ownerNames =>
                Dispatch(() => RoomShopsReceived?.Invoke(ownerNames)));

            _connection.On<string>("ShopOpened", ownerName =>
                Dispatch(() => ShopOpened?.Invoke(ownerName)));

            _connection.On<string>("ShopClosed", ownerName =>
                Dispatch(() => ShopClosed?.Invoke(ownerName)));

            _connection.On<List<ShopListingVm>>("MyShopUpdated", items =>
                Dispatch(() => MyShopUpdated?.Invoke(items)));

            _connection.On<string, string, int, long, long>("ShopSale", (buyer, itemId, qty, paid, fee) =>
                Dispatch(() => ShopSale?.Invoke(buyer, itemId, qty, paid, fee)));

            _connection.On<bool, string, string, int, long>("ShopBuyResult", (ok, err, itemId, qty, paid) =>
                Dispatch(() => ShopBuyResult?.Invoke(ok, err, itemId, qty, paid)));

            _connection.On<string>("ShopError", error =>
                Dispatch(() => ShopErrorReceived?.Invoke(error)));

            // Generic server-authoritative character sync (inventory/gold/hp/mp/progress) - applied
            // directly to the live character here (so it takes effect even if no page happens to be
            // subscribed to CharacterUpdated right now), then re-raised for any page that wants to
            // react explicitly (e.g. flashing a "+5 gold" toast).
            _connection.On<CharacterUpdateDto>("CharacterUpdated", update => Dispatch(() =>
            {
                UserAccountService.CurrentCharacter?.ApplyCharacterUpdate(update);
                CharacterUpdated?.Invoke(update);
            }));

            // Without this the game silently carried on with the offline view models against the
            // server character: nothing done after that was ever saved (SaveSession is a no-op
            // while disconnected) and it was all gone on the next login.
            var thisConnection = _connection;
            _connection.Closed += _ =>
            {
                // DisconnectAsync clears _connection before stopping, so a deliberate logout or
                // character switch doesn't count as lost.
                if (ReferenceEquals(_connection, thisConnection) && ServerApiService.Token is not null)
                    Dispatch(() => ConnectionLost?.Invoke());
                return Task.CompletedTask;
            };

            _connection.Reconnected += _ =>
            {
                Dispatch(() => HubConnected?.Invoke());
                return Task.CompletedTask;
            };

            try
            {
                await _connection.StartAsync();
                Dispatch(() => HubConnected?.Invoke());
            }
            catch (Exception ex)
            {
                LastFailureWasOutdated = ex is System.Net.Http.HttpRequestException { StatusCode: (System.Net.HttpStatusCode)426 };
                // Logged in online but the game server can't be reached: playing on offline would
                // lose everything (see Closed above).
                if (ReferenceEquals(_connection, thisConnection) && ServerApiService.Token is not null)
                    Dispatch(() => ConnectionLost?.Invoke());
            }
        }

        public static async Task DisconnectAsync()
        {
            var conn = _connection;
            if (conn is null) return;
            _connection = null;
            try { await conn.StopAsync(); } catch { }
            await conn.DisposeAsync();

            // Restore mod data now that the multiplayer session has ended.
            Myria.Lib.Core.Systems.Mods.ModLoader.ApplyMultiplayerMode(false);
        }

        public static async Task SetCharacterNameAsync(string characterName)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("SetCharacterName", characterName); } catch { }
        }

        public static async Task<bool> JoinRoomAsync(int roomId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("JoinRoom", roomId); } catch { }
            return false;
        }

        /// <summary>v0.3: the caller's dungeon run from their current room (null outside dungeons).</summary>
        public static async Task<DungeonRoomState?> GetDungeonStateAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<DungeonRoomState?>("GetDungeonState"); } catch { }
            return null;
        }

        public static async Task SendMessageAsync(string message, string channel = "room", string? target = null)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("SendMessage", message, channel, target); } catch { }
        }

        // ── Party ─────────────────────────────────────────────────────────────

        public static async Task InviteToPartyAsync(string username)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("InviteToParty", username); } catch { }
        }

        public static async Task AcceptPartyInviteAsync(string partyId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("AcceptPartyInvite", partyId); } catch { }
        }

        public static async Task DeclinePartyInviteAsync(string partyId, string fromUsername)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("DeclinePartyInvite", partyId, fromUsername); } catch { }
        }

        public static async Task LeavePartyAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("LeaveParty"); } catch { }
        }

        // ── Trade ─────────────────────────────────────────────────────────────

        public static async Task ProposeTradeAsync(string targetName)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("ProposeTrade", targetName); } catch { }
        }

        public static async Task AcceptTradeAsync(string tradeId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("AcceptTrade", tradeId); } catch { }
        }

        public static async Task DeclineTradeAsync(string tradeId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("DeclineTrade", tradeId); } catch { }
        }

        public static async Task AddTradeItemAsync(string itemId, int quantity)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("AddTradeItem", itemId, quantity); } catch { }
        }

        // Offers exactly this piece (same id, upgrade level and quality) - by id the server can only
        // guess which of several same-id pieces is meant.
        public static async Task AddTradeItemInstanceAsync(string itemId, int quantity, int upgradeLevel, float craftQuality)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("AddTradeItemInstance", itemId, quantity, upgradeLevel, craftQuality); } catch { }
        }

        public static async Task RemoveTradeItemInstanceAsync(string itemId, int upgradeLevel, float craftQuality)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("RemoveTradeItemInstance", itemId, upgradeLevel, craftQuality); } catch { }
        }

        public static async Task RemoveTradeItemAsync(string itemId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("RemoveTradeItem", itemId); } catch { }
        }

        public static async Task SetTradeGoldAsync(long amount)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("SetTradeGold", amount); } catch { }
        }

        public static async Task ConfirmTradeAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("ConfirmTrade"); } catch { }
        }

        public static async Task CancelTradeAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("CancelTrade"); } catch { }
        }

        public static async Task KickFromPartyAsync(string targetName)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("KickFromParty", targetName); } catch { }
        }

        /// <summary>Leader only: make <paramref name="targetName"/> the loot master (null: back to the leader).</summary>
        public static async Task SetPartyLootMasterAsync(string? targetName)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("SetPartyLootMaster", targetName); } catch { }
        }

        public static async Task TransferPartyLeaderAsync(string targetName)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("TransferPartyLeader", targetName); } catch { }
        }

        public static async Task UpdatePartyStatsAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("UpdatePartyStats"); } catch { }
        }

        // ── Group Combat ─────────────────────────────────────────────────────

        public static async Task<StartGroupCombatResult?> StartGroupCombatAsync(int roomId, bool soloOnly = false)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<StartGroupCombatResult>("StartGroupCombat", roomId, soloOnly); } catch { }
            return null;
        }

        public static async Task<GroupCombatSnapshot?> GroupCharacterAttackAsync(int targetMonsterIndex)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<GroupCombatSnapshot>("GroupCharacterAttack", targetMonsterIndex); } catch { }
            return null;
        }

        public static async Task<GroupCombatSnapshot?> GroupCharacterCastSkillAsync(string skillId, int targetIndex)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<GroupCombatSnapshot>("GroupCharacterCastSkill", skillId, targetIndex); } catch { }
            return null;
        }

        public static async Task<GroupCombatSnapshot?> GroupCharacterUseItemAsync(string itemId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<GroupCombatSnapshot>("GroupCharacterUseItem", itemId); } catch { }
            return null;
        }

        // ── Adventurers' Guild + dynamic quests (v0.3 quest rework) ─────────

        public static async Task<bool> JoinAdventurersGuildAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("JoinAdventurersGuild"); } catch { }
            return false;
        }

        public static async Task<bool> LeaveAdventurersGuildAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("LeaveAdventurersGuild"); } catch { }
            return false;
        }

        /// <summary>Supply requests (normal NPC) or bounties (guild house, members only) on offer now.</summary>
        public static async Task<List<DynamicQuestOfferDto>> GetDynamicQuestOffersAsync(string npcId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<List<DynamicQuestOfferDto>>("GetDynamicQuestOffers", npcId); } catch { }
            return new();
        }

        /// <summary>Takes an offer; null if it's gone or not takeable here.</summary>
        public static async Task<DynamicQuestDto?> AcceptDynamicQuestAsync(string token)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<DynamicQuestDto?>("AcceptDynamicQuest", token); } catch { }
            return null;
        }

        // ── PvP (v0.3) ───────────────────────────────────────────────────────

        public static async Task<List<PvpTargetInfo>> GetPvpTargetsAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<List<PvpTargetInfo>>("GetPvpTargets"); } catch { }
            return new();
        }

        public static async Task<StartPvpResult?> StartPvpFightAsync(string targetName, bool partyFight)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<StartPvpResult>("StartPvpFight", targetName, partyFight); } catch { }
            return null;
        }

        public static async Task<PvpSnapshot?> PvpAttackAsync(int opponentIndex)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<PvpSnapshot?>("PvpAttack", opponentIndex); } catch { }
            return null;
        }

        public static async Task<PvpSnapshot?> PvpCastSkillAsync(string skillId, int targetIndex)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<PvpSnapshot?>("PvpCastSkill", skillId, targetIndex); } catch { }
            return null;
        }

        public static async Task<PvpSnapshot?> PvpUseItemAsync(string itemId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<PvpSnapshot?>("PvpUseItem", itemId); } catch { }
            return null;
        }

        public static async Task PvpFleeAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("PvpFlee"); } catch { }
        }

        /// <summary>Asks the server to skip the current turn if it has stalled past the timeout
        /// (the server decides; harmless to call early).</summary>
        public static async Task PvpSkipStalledTurnAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync<bool>("PvpSkipStalledTurn"); } catch { }
        }

        /// <summary>On-demand resync for a group fight - null means the server doesn't think the
        /// caller is in an active one (already ended, or the local turn belief was simply wrong).</summary>
        public static async Task<GroupCombatSnapshot?> GetGroupCombatStateAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<GroupCombatSnapshot?>("GetGroupCombatState"); } catch { }
            return null;
        }

        // ── Shop ─────────────────────────────────────────────────────────────

        public static async Task OpenShopAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("OpenShop"); } catch { }
        }

        public static async Task CloseShopAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("CloseShop"); } catch { }
        }

        public static async Task<List<ShopListingVm>> GetMyShopAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<List<ShopListingVm>>("GetMyShop"); } catch { }
            return new();
        }

        // Shop calls name the exact piece (id + upgrade level + craft quality): stored rows keep
        // the upgrade state, and same-id pieces at different levels are separate rows.
        public static async Task<bool> DepositShopItemAsync(string itemId, int quantity, int upgradeLevel = 0, float craftQuality = 1f)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("DepositShopItemInstance", itemId, quantity, upgradeLevel, craftQuality); } catch { }
            return false;
        }

        public static async Task<int> WithdrawShopItemAsync(string itemId, int quantity, int upgradeLevel = 0, float craftQuality = 1f)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<int>("WithdrawShopItemInstance", itemId, quantity, upgradeLevel, craftQuality); } catch { }
            return 0;
        }

        public static async Task SetShopItemPriceAsync(string itemId, long price, int upgradeLevel = 0, float craftQuality = 1f)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("SetShopItemPriceInstance", itemId, price, upgradeLevel, craftQuality); } catch { }
        }

        public static async Task UnlistShopItemAsync(string itemId, int upgradeLevel = 0, float craftQuality = 1f)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("UnlistShopItemInstance", itemId, upgradeLevel, craftQuality); } catch { }
        }

        public static async Task<List<ShopListingVm>> BrowseShopAsync(string ownerName)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<List<ShopListingVm>>("BrowseShop", ownerName); } catch { }
            return new();
        }

        public static async Task BuyFromShopAsync(string ownerName, string itemId, int qty, int upgradeLevel = 0, float craftQuality = 1f)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("BuyFromShopInstance", ownerName, itemId, qty, upgradeLevel, craftQuality); } catch { }
        }

        // ── Session ───────────────────────────────────────────────────────────

        public static async Task<bool> LoadCharacterOnServerAsync(string characterName)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("LoadCharacter", characterName); } catch { }
            return false;
        }

        public static async Task SaveSessionAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("SaveSession"); } catch { }
        }

        // ── NPC Shop ──────────────────────────────────────────────────────────

        public static async Task<List<string>?> GetNpcShopItemsAsync(string npcId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<List<string>>("GetNpcShopItems", npcId); } catch { }
            return null;
        }

        public static async Task<NpcShopBuyResult?> BuyFromNpcShopAsync(string npcId, string itemId, int quantity)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<NpcShopBuyResult>("BuyFromNpcShop", npcId, itemId, quantity); } catch { }
            return null;
        }

        public static async Task<NpcSellResult?> SellItemToNpcAsync(string itemId, int quantity)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<NpcSellResult>("SellItemToNpc", itemId, quantity); } catch { }
            return null;
        }

        /// <summary>Sells exactly this equipment piece (its upgrade level and craft quality), not the first with its id.</summary>
        public static async Task<NpcSellResult?> SellItemToNpcInstanceAsync(string itemId, int quantity, int upgradeLevel, float craftQuality)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<NpcSellResult>("SellItemToNpcInstance", itemId, quantity, upgradeLevel, craftQuality); } catch { }
            return null;
        }

        // ── Inventory ─────────────────────────────────────────────────────────

        public static async Task<EquipItemResult> EquipItemAsync(string itemId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<EquipItemResult>("EquipItem", itemId); } catch (Exception ex) { return new EquipItemResult(false, ex.Message); }
            return new EquipItemResult(false, "Not connected.");
        }

        /// <summary>Upgrades exactly this item (id + upgrade state), not just the first with its id.</summary>
        public static async Task<UpgradeActionResult?> UpgradeAsync(string npcId, EquipmentItem item)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<UpgradeActionResult>("UpgradeInstance", npcId, item.Id, item.UpgradeLevel, item.CraftQuality); }
                catch { }
            return null;
        }

        /// <summary>Equips exactly this item (id + upgrade state), not just the first with its id.</summary>
        public static async Task<EquipItemResult> EquipItemAsync(EquipmentItem item)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<EquipItemResult>("EquipItemInstance", item.Id, item.UpgradeLevel, item.CraftQuality); }
                catch (Exception ex) { return new EquipItemResult(false, ex.Message); }
            return new EquipItemResult(false, "Not connected.");
        }

        /// <summary>Equips exactly this item into a chosen slot (e.g. one of the six ring slots).</summary>
        public static async Task<EquipItemResult> EquipItemToSlotAsync(EquipmentItem item, string slotKey)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<EquipItemResult>("EquipItemToSlot", item.Id, item.UpgradeLevel, item.CraftQuality, slotKey); }
                catch (Exception ex) { return new EquipItemResult(false, ex.Message); }
            return new EquipItemResult(false, "Not connected.");
        }

        /// <summary>Mirrors client-side class switching onto the server's session character
        /// (see GameHub.ChangeClass).</summary>
        public static async Task<bool> ChangeClassAsync(string cls)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("ChangeClass", cls); } catch { }
            return false;
        }

        /// <summary>Mirrors client-side active-job switching onto the server's session character
        /// (see GameHub.ToggleJob).</summary>
        public static async Task<bool> ToggleJobAsync(string? jobId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("ToggleJob", jobId); } catch { }
            return false;
        }

        /// <summary>Mirrors client-side rune granting onto the server's session character
        /// (see GameHub.GrantRune).</summary>
        public static async Task<bool> GrantRuneAsync(string baseRuneId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("GrantRune", baseRuneId); } catch { }
            return false;
        }

        /// <summary>Mirrors client-side quest accept/return onto the server's session character
        /// (see GameHub.QuestAction) - without this, quest rewards (including XP) never reach
        /// the server's session copy.</summary>
        public static async Task<bool> AbandonQuestAsync(string questId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("AbandonQuest", questId); } catch { }
            return false;
        }

        public static async Task<bool> QuestActionAsync(string questId, bool isReturn)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("QuestAction", questId, isReturn); } catch { }
            return false;
        }

        /// <summary>Mirrors client-side stat point allocation onto the server's session character
        /// (see GameHub.SyncStatAllocation) - without this the server keeps using login-time stats
        /// for MaxHealth/MaxMana in Heal, combat, etc.</summary>
        public static async Task SyncStatAllocationAsync(int strengthAdded, int dexterityAdded, int enduranceAdded,
            int intelligenceAdded, int spiritAdded, int unusedPoints)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try
                {
                    await _connection.InvokeAsync("SyncStatAllocation",
                        strengthAdded, dexterityAdded, enduranceAdded, intelligenceAdded, spiritAdded, unusedPoints);
                }
                catch { }
        }

        public static async Task<bool> UnequipItemAsync(string slotType)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("UnequipItem", slotType); } catch { }
            return false;
        }

        public static async Task<bool> UseItemAsync(string itemId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("UseItem", itemId); } catch { }
            return false;
        }

        // ── Skills ────────────────────────────────────────────────────────────

        public static async Task<bool> SlotSkillAsync(string source, string skillId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("SlotSkill", source, skillId); } catch { }
            return false;
        }

        public static async Task<bool> UnslotSkillAsync(string source, string skillId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("UnslotSkill", source, skillId); } catch { }
            return false;
        }

        public static async Task<bool> ReorderSkillSlotAsync(int fromIndex, int toIndex)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("ReorderSkillSlot", fromIndex, toIndex); } catch { }
            return false;
        }

        public static async Task<bool> SpendSkillPointAsync(string skillId, string upgradeId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("SpendSkillPoint", skillId, upgradeId); } catch { }
            return false;
        }

        private static HashSet<string> _roomCharacters = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Other characters in your current room (RoomCharacters/CharacterEntered/CharacterLeft pushes).</summary>
        public static IReadOnlyCollection<string> RoomCharacterNames => _roomCharacters;

        /// <summary>The party's members (character names, yourself included) from the last PartyUpdated
        /// push; empty when not in a party.</summary>
        public static IReadOnlyList<string> PartyMemberNames { get; private set; } = new List<string>();

        /// <summary>Casts a lasting-buff skill (the Druid's Verdant Vigor) outside a fight on yourself
        /// (target null) or anyone in the same room. The result comes with a CharacterUpdated push.</summary>
        public static async Task<CastSkillResult> CastSkillOutOfCombatAsync(string skillId, string? targetName)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<CastSkillResult>("CastSkillOutOfCombat", skillId, targetName); } catch { }
            return new CastSkillResult(false, "Not connected", 0, null);
        }

        public static async Task<bool> RespecSkillAsync(string skillId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<bool>("RespecSkill", skillId); } catch { }
            return false;
        }

        public static async Task AbandonCombatAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("AbandonCombat"); } catch { }
        }

        // ── Game actions ──────────────────────────────────────────────────────

        public static async Task<GatherActionResult?> GatherAsync(int roomId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<GatherActionResult>("Gather", roomId); } catch { }
            return null;
        }

        public static async Task<CraftActionResult?> CraftAsync(string npcId, string recipeId, int quantity)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<CraftActionResult>("Craft", npcId, recipeId, quantity); } catch { }
            return null;
        }

        /// <summary>Jobs-page crafting for the active job (server resolves the NPC itself).</summary>
        public static async Task<CraftActionResult?> CraftFromJobAsync(string recipeId, int quantity)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<CraftActionResult>("CraftFromJob", recipeId, quantity); } catch { }
            return null;
        }

        public static async Task<UpgradeActionResult?> UpgradeAsync(string npcId, string itemId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<UpgradeActionResult>("Upgrade", npcId, itemId); } catch { }
            return null;
        }

        public static async Task<StartCombatResult?> StartCombatAsync(int roomId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<StartCombatResult>("StartCombat", roomId); } catch { }
            return null;
        }

        public static async Task<HealActionResult?> HealAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<HealActionResult>("Heal"); } catch { }
            return null;
        }

        public static async Task<CharacterProgressResult?> GetCharacterProgressAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<CharacterProgressResult?>("GetCharacterProgress"); } catch { }
            return null;
        }

        public static async Task<List<QuestProgressState>> GetActiveQuestProgressAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<List<QuestProgressState>>("GetActiveQuestProgress"); } catch { }
            return [];
        }

        public static async Task<CombatTurnResult?> CharacterAttackAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<CombatTurnResult>("CharacterAttack"); } catch { }
            return null;
        }

        public static async Task<CombatTurnResult?> CharacterCastSkillAsync(string skillId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<CombatTurnResult>("CharacterCastSkill", skillId); } catch { }
            return null;
        }

        public static async Task<CombatTurnResult?> CharacterUseItemAsync(string itemId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { return await _connection.InvokeAsync<CombatTurnResult>("CharacterUseItem", itemId); } catch { }
            return null;
        }

        // ── Guild events ──────────────────────────────────────────────────────

        public static event Action<string, string>? GuildMemberOnline;    // name, rank
        public static event Action<string>?         GuildMemberOffline;   // name
        public static event Action<string, string>? GuildMemberJoined;    // name, rank
        public static event Action<string, bool>?   GuildMemberLeft;      // name, wasKicked
        public static event Action<string, string>? GuildRankChanged;     // name, newRank
        public static event Action<string, string>? GuildLeaderChanged;   // oldLeader, newLeader
        public static event Action<string>?         GuildRookieAdded;     // name
        public static event Action?                 GuildDisbanded;
        public static event Action?                 GuildLeft;
        public static event Action?                 GuildKicked;
        public static event Action<int, int, string?, string?, bool>? GuildInviteReceived; // inviteId, guildId, guildName, guildTag, isRookie
        public static event Action<string>?         GuildError;

        // ── Guild hub wrappers ────────────────────────────────────────────────

        public static async Task GuildSendInviteAsync(string targetName, bool asRookie)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("GuildSendInvite", targetName, asRookie); } catch { }
        }

        public static async Task GuildAcceptInviteAsync(int inviteId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("GuildAcceptInvite", inviteId); } catch { }
        }

        public static async Task GuildDeclineInviteAsync(int inviteId)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("GuildDeclineInvite", inviteId); } catch { }
        }

        public static async Task GuildLeaveAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("GuildLeave"); } catch { }
        }

        public static async Task GuildKickAsync(string targetName)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("GuildKick", targetName); } catch { }
        }

        public static async Task GuildPromoteAsync(string targetName)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("GuildPromote", targetName); } catch { }
        }

        public static async Task GuildDemoteAsync(string targetName)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("GuildDemote", targetName); } catch { }
        }

        public static async Task GuildTransferLeadershipAsync(string targetName)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("GuildTransferLeadership", targetName); } catch { }
        }

        public static async Task GuildDisbandAsync()
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("GuildDisband"); } catch { }
        }

        public static async Task GuildHireRookieAsync(string rookieName)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("GuildHireRookie", rookieName); } catch { }
        }

        public static async Task GuildPromoteRookieAsync(string rookieName)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("GuildPromoteRookie", rookieName); } catch { }
        }

        public static async Task GuildFireRookieAsync(string rookieName)
        {
            if (_connection?.State == HubConnectionState.Connected)
                try { await _connection.InvokeAsync("GuildFireRookie", rookieName); } catch { }
        }

        private static void Dispatch(Action action)
        {
            if (System.Windows.Application.Current?.Dispatcher is { } d)
                d.Invoke(action);
        }
    }
}
