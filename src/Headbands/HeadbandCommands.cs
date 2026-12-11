using System;
using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Headband commands: /hv issuer|die|headband|emblem, /hvadmin emblem, /sa emblem|headband|die.</summary>
    public partial class HeadbandSystem
    {
        static TextCommandResult Ok(string m) => TextCommandResult.Success(m);
        static TextCommandResult Fail(string m) => TextCommandResult.Error(m);

        void RegisterCommands(ICoreServerAPI api)
        {
            var p = api.ChatCommands.Parsers;
            var hv = api.ChatCommands.Get("hiddenvillage");
            if (hv != null)
            {
                hv.BeginSubCommand("issuer").WithDescription("Headband Issuers of your village (Kage, Advisors and appointees): issuer list | add <player> | remove <player>")
                    .WithArgs(p.Word("list|add|remove"), p.OptionalWord("player")).HandleWith(OnIssuer).EndSubCommand()
                  .BeginSubCommand("die").WithDescription("Your village's stamp dies (Issuers): die list | revoke <number>")
                    .WithArgs(p.Word("list|revoke"), p.OptionalInt("number", 0)).HandleWith(OnDie).EndSubCommand()
                  .BeginSubCommand("headband").WithDescription("The headband or die in your hand (Issuers): headband inspect | revoke")
                    .WithArgs(p.Word("inspect|revoke")).HandleWith(OnHeadband).EndSubCommand()
                  .BeginSubCommand("emblem").WithDescription("Show your village's emblem: version, who carved it, dies and headbands.")
                    .HandleWith(OnEmblemInfo).EndSubCommand();
            }
            var admin = api.ChatCommands.Get("hvadmin");
            admin?.BeginSubCommand("emblem").WithDescription("Village emblems: emblem <village> info | clear | test (sets a built-in test emblem)")
                .WithArgs(p.Word("info|clear|test"), p.All("village")).HandleWith(OnAdminEmblem).EndSubCommand();

            var sa = api.ChatCommands.Get("shinobi");
            if (sa != null)
            {
                sa.BeginSubCommand("emblem").WithDescription("Headband tests: emblem test [player] gives a headband stamped with a built-in test emblem (checks emblem rendering, never genuine).")
                    .WithArgs(p.Word("test"), p.OptionalWord("player")).HandleWith(OnSaEmblem).EndSubCommand()
                  .BeginSubCommand("headband").WithDescription("Give a genuine headband of a village's current emblem: headband <player> <village> [blue|black|red]")
                    .WithArgs(p.Word("player"), p.Word("village"), p.OptionalWord("cloth")).HandleWith(OnSaHeadband).EndSubCommand()
                  .BeginSubCommand("fixheadbands").WithDescription("Turn old canon headbands (leaf, sand, mist, cloud, stone) in a player's inventories into plain blanks: fixheadbands [player]")
                    .WithArgs(p.OptionalWord("player")).HandleWith(OnSaFixHeadbands).EndSubCommand()
                  .BeginSubCommand("die").WithDescription("Give a die: die <player> <village> [genuine|forged|blank], or die <player> blank (no village needed)")
                    .WithArgs(p.Word("player"), p.Word("village"), p.OptionalWord("kind")).HandleWith(OnSaDie).EndSubCommand();
            }
        }

        IServerPlayer Caller(TextCommandCallingArgs a) => a.Caller.Player as IServerPlayer;

        TextCommandResult OnSaFixHeadbands(TextCommandCallingArgs a)
        {
            string name = a.Parsers[0].IsMissing ? null : a[0] as string;
            var target = name == null ? Caller(a) : FindOnline(name);
            if (target == null) return Fail("Player not found (must be online).");
            int n = ConvertCanonHeadbands(target);
            return Ok(n == 0 ? $"No old canon headbands found on {target.PlayerName}." : $"Turned {n} old canon headband stack(s) of {target.PlayerName} into plain blanks.");
        }

        IServerPlayer FindOnline(string name) => sapi.World.AllOnlinePlayers.FirstOrDefault(x => string.Equals(x.PlayerName, name, StringComparison.OrdinalIgnoreCase)) as IServerPlayer;

        string NoVillageText(string name)
        {
            var names = villages?.All?.Select(x => x.Name).ToList();
            if (names == null || names.Count == 0)
                return $"There is no village named '{name}'. No villages exist yet: found one with /hv found <name> (you become its Kage), then try again.";
            return $"There is no village named '{name}'. Villages: {string.Join(", ", names)}.";
        }

        Village FindVillage(string name)
        {
            var v = villages?.GetVillageByName(name);
            if (v == null && int.TryParse(name, out int id)) v = villages?.GetVillageById(id);
            return v;
        }

        TextCommandResult OnIssuer(TextCommandCallingArgs a)
        {
            var me = Caller(a);
            if (me == null) return Fail("Players only.");
            var v = villages?.GetVillageOf(me.PlayerUID);
            if (v == null) return Fail("You are not in a hidden village.");
            string verb = (a[0] as string ?? "list").ToLowerInvariant();
            string name = a[1] as string;
            var st = State(v.Id);
            if (verb == "list")
            {
                var officers = v.Members.Where(kv => kv.Value.Rank >= VillageRank.Advisor).Select(kv => kv.Value.Name + (kv.Value.Rank == VillageRank.Kage ? " (Kage)" : " (Advisor)"));
                var appointed = st.Issuers.Where(kv => v.Members.ContainsKey(kv.Key) && !(v.LeaderUid == kv.Key || v.IsOfficer(kv.Key))).Select(kv => kv.Value);
                return Ok($"Headband Issuers of {v.Name}: {string.Join(", ", officers.Concat(appointed))}");
            }
            if (!CanAppoint(v, me.PlayerUID)) return Fail("Only the Kage or an Advisor can appoint Issuers.");
            if (string.IsNullOrWhiteSpace(name)) return Fail("Name a player: issuer add|remove <player>");
            var m = v.Members.FirstOrDefault(kv => string.Equals(kv.Value.Name, name, StringComparison.OrdinalIgnoreCase));
            if (m.Key == null) return Fail($"{name} is not a member of {v.Name}.");
            if (verb == "add")
            {
                if (v.LeaderUid == m.Key || v.IsOfficer(m.Key)) return Fail($"{m.Value.Name} is the Kage or an Advisor and already issues headbands.");
                if (st.Issuers.ContainsKey(m.Key)) return Fail($"{m.Value.Name} is already an Issuer.");
                st.Issuers[m.Key] = m.Value.Name;
                Changed(v.Id); Save();
                Tell(sapi.World.PlayerByUid(m.Key) as IServerPlayer, $"You are now a Headband Issuer of {v.Name}: you can bind stamp dies and stamp genuine headbands.");
                return Ok($"{m.Value.Name} is now a Headband Issuer.");
            }
            if (verb == "remove")
            {
                if (!st.Issuers.Remove(m.Key)) return Fail($"{m.Value.Name} is not an appointed Issuer.");
                Changed(v.Id); Save();
                Tell(sapi.World.PlayerByUid(m.Key) as IServerPlayer, $"You are no longer a Headband Issuer of {v.Name}.");
                return Ok($"{m.Value.Name} is no longer a Headband Issuer.");
            }
            return Fail("Use: issuer list | add <player> | remove <player>");
        }

        TextCommandResult OnDie(TextCommandCallingArgs a)
        {
            var me = Caller(a);
            var v = me == null ? null : IssuerVillage(me.PlayerUID);
            if (v == null) return Fail("Only the Kage, Advisors and Issuers of a village can manage its dies.");
            var st = State(v.Id);
            string verb = (a[0] as string ?? "list").ToLowerInvariant();
            if (verb == "list")
            {
                if (st.Dies.Count == 0) return Ok($"{v.Name} has no stamp dies yet.");
                var sb = new StringBuilder($"Stamp dies of {v.Name}:");
                foreach (var d in st.Dies.Values.OrderBy(d => d.No))
                {
                    int count = st.Headbands.Values.Count(h => h.Die == d.No);
                    sb.Append($"\n#{d.No}: bound by {d.BoundBy} {new DateTime(d.Utc, DateTimeKind.Utc):yyyy-MM-dd}, emblem v{d.Rev}, {count} headbands{(d.Revoked ? ", REVOKED" : "")}");
                }
                return Ok(sb.ToString());
            }
            if (verb == "revoke")
            {
                int no = (int)a[1];
                if (!st.Dies.TryGetValue(no, out var d)) return Fail($"There is no die #{no}.");
                if (d.Revoked) return Fail($"Die #{no} is already revoked.");
                d.Revoked = true;
                Changed(v.Id); Save();
                return Ok($"Die #{no} is revoked. Headbands it stamps from now on are forgeries; ones it already made stay genuine.");
            }
            return Fail("Use: die list | revoke <number>");
        }

        TextCommandResult OnHeadband(TextCommandCallingArgs a)
        {
            var me = Caller(a);
            if (me == null) return Fail("Players only.");
            var s = me.InventoryManager?.ActiveHotbarSlot?.Itemstack;
            if (s == null || !(IsStampedHeadband(s) || IsBoundDie(s))) return Fail("Hold a stamped headband or a bound die.");
            var v = IssuerVillage(me.PlayerUID);
            if (v == null) return Fail("Only the Kage, Advisors and Issuers of a village can judge its headbands.");
            TryGetEmblem(s, out int vid, out _);
            if (vid != v.Id) return Ok("This is not your village's emblem. You can't tell whether it is genuine.");
            string verb = (a[0] as string ?? "inspect").ToLowerInvariant();
            if (verb == "inspect") return Ok(Verdict(v, s) ?? "?");
            if (verb == "revoke")
            {
                if (v.LeaderUid != me.PlayerUID && !v.IsOfficer(me.PlayerUID)) return Fail("Only the Kage or an Advisor can revoke headbands.");
                var st = State(v.Id);
                if (IsDie(s.Collectible))
                {
                    int no = s.Attributes.GetInt(AttrDieNo);
                    if (!st.Dies.TryGetValue(no, out var d)) return Fail("This die is a forgery; there is nothing to revoke.");
                    d.Revoked = true;
                }
                else
                {
                    string serial = s.Attributes.GetString(AttrSerial);
                    if (serial == null || !st.Headbands.TryGetValue(serial, out var h)) return Fail("This headband is a forgery; there is nothing to revoke.");
                    h.Revoked = true; h.RevokedBy = me.PlayerName;
                }
                Changed(v.Id); Save();
                return Ok("Revoked. Issuers of your village now see it as revoked.");
            }
            return Fail("Use: headband inspect | revoke");
        }

        TextCommandResult OnEmblemInfo(TextCommandCallingArgs a)
        {
            var me = Caller(a);
            var v = me == null ? null : villages?.GetVillageOf(me.PlayerUID);
            if (v == null) return Fail("You are not in a hidden village.");
            var st = State(v.Id, false);
            if (st == null || st.CurrentRev == 0)
                return Ok($"{v.Name} has no emblem yet. A Kage, Advisor or Issuer carves it: put a blank stamp die on an engraver's block, hold a chisel with a hammer in your off hand and right-click it.");
            data.Emblems.TryGetValue(EmblemKey(v.Id, st.CurrentRev), out var e);
            var sb = new StringBuilder($"Emblem of {v.Name}: version {st.CurrentRev}, carved by {e?.CarvedBy ?? "?"}");
            if (e != null) sb.Append($" on {new DateTime(e.Utc, DateTimeKind.Utc):yyyy-MM-dd}");
            sb.Append($". {st.Dies.Values.Count(d => !d.Revoked)} active dies, {st.Headbands.Count(h => !h.Value.Revoked)} genuine headbands.");
            if (IsIssuer(v, me.PlayerUID)) sb.Append(" You are an Issuer.");
            if (CanRecarve(v, me.PlayerUID)) sb.Append(" To carve a new emblem, sneak while you chisel a blank die (old dies are revoked).");
            return Ok(sb.ToString());
        }

        TextCommandResult OnAdminEmblem(TextCommandCallingArgs a)
        {
            if (!(a.Caller.HasPrivilege(VillageSystem.AdminPrivilege) || a.Caller.HasPrivilege(Privilege.controlserver))) return Fail("Needs village admin rights.");
            string verb = (a[0] as string ?? "info").ToLowerInvariant();
            var v = FindVillage(a[1] as string);
            if (v == null) return Fail(NoVillageText(a[1] as string));
            var st = State(v.Id);
            switch (verb)
            {
                case "info":
                    return Ok($"{v.Name}: emblem version {st.CurrentRev} (next {st.NextRev}), {st.Dies.Count} dies, {st.Headbands.Count} registered headbands, appointed Issuers: {string.Join(", ", st.Issuers.Values)}");
                case "clear":
                    if (st.CurrentRev == 0) return Fail($"{v.Name} has no emblem.");
                    st.CurrentRev = 0;
                    foreach (var d in st.Dies.Values) d.Revoked = true;
                    Changed(v.Id); Save(); BroadcastEmblems();
                    return Ok($"{v.Name} has no emblem now; its dies are revoked. Its Issuers can carve a new one.");
                case "test":
                    {
                        var m = Emblem.TestPattern();
                        SetEmblem(v, st, m, "admin");
                        return Ok($"{v.Name} now uses the built-in test emblem (version {st.CurrentRev}).");
                    }
            }
            return Fail("Use: emblem <village> info|clear|test");
        }

        IServerPlayer TargetOr(TextCommandCallingArgs a, int idx)
        {
            string name = a[idx] as string;
            return string.IsNullOrEmpty(name) ? Caller(a) : FindOnline(name);
        }

        static void Give(IServerPlayer p, ItemStack s)
        {
            if (!p.InventoryManager.TryGiveItemstack(s, true)) p.Entity.World.SpawnItemEntity(s, p.Entity.Pos.XYZ);
        }

        ItemStack NewHeadband(string cloth, string symbol)
        {
            var item = sapi.World.GetItem(new AssetLocation("shinobiarts", HitaiateEngravingSystem.CodeFor(cloth ?? "blue", symbol, "forehead")));
            return item == null ? null : new ItemStack(item);
        }

        TextCommandResult OnSaEmblem(TextCommandCallingArgs a)
        {
            var p = TargetOr(a, 1);
            if (p == null) return Fail("Player not online.");
            var s = NewHeadband("blue", "stamped");
            if (s == null) return Fail("Headband item missing.");
            s.Attributes.SetInt(AttrVillage, Emblem.TestVillageId);
            s.Attributes.SetInt(AttrRev, 1);
            s.Attributes.SetString(AttrSerial, NewSerial());
            s.Attributes.SetString(AttrVName, "the test emblem");
            Give(p, s);
            return Ok($"Gave {p.PlayerName} a headband with the built-in test emblem (a pine tree). Wear it and hold one to check how the emblem draws.");
        }

        TextCommandResult OnSaHeadband(TextCommandCallingArgs a)
        {
            var p = TargetOr(a, 0);
            if (p == null) return Fail("Player not online.");
            var v = FindVillage(a[1] as string);
            if (v == null) return Fail(NoVillageText(a[1] as string));
            var st = State(v.Id);
            if (st.CurrentRev == 0) return Fail($"{v.Name} has no emblem yet (try /hvadmin emblem test {v.Name}).");
            string cloth = (a[2] as string) ?? "blue";
            var s = NewHeadband(cloth, "stamped");
            if (s == null) return Fail("Cloth must be blue, black or red.");
            string serial = NewSerial();
            s.Attributes.SetInt(AttrVillage, v.Id);
            s.Attributes.SetInt(AttrRev, st.CurrentRev);
            s.Attributes.SetString(AttrSerial, serial);
            s.Attributes.SetString(AttrVName, v.Name);
            st.Headbands[serial] = new HeadbandRecord { Stamper = "admin", Die = 0, Rev = st.CurrentRev, Utc = DateTime.UtcNow.Ticks };
            Changed(v.Id); Save();
            Give(p, s);
            return Ok($"Gave {p.PlayerName} a genuine {v.Name} headband.");
        }

        TextCommandResult OnSaDie(TextCommandCallingArgs a)
        {
            var p = TargetOr(a, 0);
            if (p == null) return Fail("Player not online.");
            string vname = a[1] as string;
            string kind = ((a[2] as string) ?? "genuine").ToLowerInvariant();
            if (string.Equals(vname, "blank", StringComparison.OrdinalIgnoreCase)) kind = "blank";
            var blank = sapi.World.GetItem(new AssetLocation("shinobiarts", "stampdie-blank-iron"));
            if (blank == null) return Fail("Die item missing.");
            // A blank die belongs to no village yet.
            if (kind == "blank") { Give(p, new ItemStack(blank)); return Ok($"Gave {p.PlayerName} a blank die."); }
            var v = FindVillage(vname);
            if (v == null) return Fail(NoVillageText(vname));
            var st = State(v.Id);
            if (st.CurrentRev == 0) return Fail($"{v.Name} has no emblem yet.");
            var s = new ItemStack(sapi.World.GetItem(new AssetLocation("shinobiarts", "stampdie-bound-iron")));
            s.Attributes.SetInt(AttrVillage, v.Id);
            s.Attributes.SetInt(AttrRev, st.CurrentRev);
            s.Attributes.SetString(AttrVName, v.Name);
            if (kind == "forged") s.Attributes.SetInt(AttrDieNo, 0);
            else
            {
                int no = st.NextDie++;
                st.Dies[no] = new DieRecord { No = no, Rev = st.CurrentRev, BoundBy = "admin", Utc = DateTime.UtcNow.Ticks };
                s.Attributes.SetInt(AttrDieNo, no);
                Changed(v.Id); Save();
            }
            Give(p, s);
            return Ok($"Gave {p.PlayerName} a {kind} die of {v.Name}.");
        }
    }
}
