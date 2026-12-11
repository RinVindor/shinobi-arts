using System;
using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Kage hat commands: /hv kagehat (status for members), /sa kagehat give|claim|reissue|check|info (admin tests).</summary>
    public partial class KageHatSystem
    {
        static TextCommandResult Ok(string m) => TextCommandResult.Success(m);
        static TextCommandResult Fail(string m) => TextCommandResult.Error(m);

        void RegisterCommands(ICoreServerAPI api)
        {
            var p = api.ChatCommands.Parsers;
            api.ChatCommands.Get("hiddenvillage")?
                .BeginSubCommand("kagehat").WithDescription("Your village's Kage hat: who wears it, its colour, and how to make one.")
                .HandleWith(OnHvKageHat).EndSubCommand();

            api.ChatCommands.Get("shinobi")?
                .BeginSubCommand("kagehat").WithDescription(
                    "Kage hat tests: kagehat give <player> [colour] (unclaimed hat) | claim <player> (bind the hat in their hand to their village as Kage, no painting) | " +
                    "reissue <village> (retire the old hat and give the Kage a new one with the saved design) | check [player] (remove retired hats, convert canon hats, hand out waiting hats) | info <village>")
                .WithArgs(p.Word("give|claim|reissue|check|info"), p.OptionalWord("target"), p.OptionalWord("colour"))
                .HandleWith(OnSaKageHat).EndSubCommand();
        }

        IServerPlayer FindOnline(string name) => sapi.World.AllOnlinePlayers.FirstOrDefault(x => string.Equals(x.PlayerName, name, StringComparison.OrdinalIgnoreCase)) as IServerPlayer;

        Village FindVillage(string name)
        {
            if (name == null) return null;
            var v = villages?.GetVillageByName(name);
            if (v == null && int.TryParse(name, out int id)) v = villages?.GetVillageById(id);
            return v;
        }

        string Describe(Village v)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Kage hat of {v.Name}:");
            if (v.HatSerial == 0)
            {
                sb.AppendLine("No Kage hat yet. The Kage sews one (3 white cloth under 1 cloth of any colour), then sneak + right-clicks it in hand to claim it and paint its symbol.");
                return sb.ToString().TrimEnd();
            }
            string owner = v.HatOwnerUid == null ? "nobody" : (sapi.World.PlayerByUid(v.HatOwnerUid)?.PlayerName ?? v.LeaderName);
            sb.AppendLine($"Hat #{v.HatSerial}, worn by {owner}. Colour: {(KageHatArt.IsColor(v.HatColor) ? v.HatColor : KageHatArt.DefaultColor)}. Symbol: {(v.HatMask == null ? "none" : "painted")}.");
            if (v.HatPending) sb.AppendLine($"Waiting for {v.LeaderName} to log in to receive it.");
            sb.Append("Re-dye: hat + 1 cloth in the crafting grid. Repaint: sneak + right-click it in hand.");
            return sb.ToString();
        }

        TextCommandResult OnHvKageHat(TextCommandCallingArgs a)
        {
            var me = a.Caller.Player as IServerPlayer;
            var v = me == null ? null : villages?.GetVillageOf(me.PlayerUID);
            if (v == null) return Fail("You are not in a hidden village.");
            return Ok(Describe(v));
        }

        TextCommandResult OnSaKageHat(TextCommandCallingArgs a)
        {
            string mode = a[0] as string;
            string target = a.Parsers[1].IsMissing ? null : a[1] as string;
            string extra = a.Parsers[2].IsMissing ? null : a[2] as string;
            var caller = a.Caller.Player as IServerPlayer;
            switch (mode)
            {
                case "give":
                    {
                        var pl = target == null ? caller : FindOnline(target);
                        if (pl == null) return Fail("Player not found (must be online).");
                        string col = extra ?? "red";
                        if (!KageHatArt.IsColor(col)) return Fail("Colours: " + string.Join(", ", KageHatArt.Colors.Keys));
                        var item = HatItem;
                        if (item == null) return Fail("The kagehat item is missing.");
                        var s = new ItemStack(item);
                        s.Attributes.SetString(ItemKageHat.AttrColor, col);
                        Give(pl, s);
                        return Ok($"Gave {pl.PlayerName} an unclaimed {col} Kage hat.");
                    }
                case "claim":
                    {
                        var pl = target == null ? caller : FindOnline(target);
                        if (pl == null) return Fail("Player not found (must be online).");
                        var slot = pl.InventoryManager.ActiveHotbarSlot;
                        if (!ItemKageHat.IsKageHat(slot?.Itemstack)) return Fail($"{pl.PlayerName} must hold a Kage hat.");
                        var v = villages?.GetVillageOf(pl.PlayerUID);
                        if (v == null || v.LeaderUid != pl.PlayerUID) return Fail($"{pl.PlayerName} is not a Kage (try /hvadmin setleader).");
                        v.HatSerial++;
                        v.HatOwnerUid = pl.PlayerUID;
                        v.HatPending = false;
                        Bind(slot.Itemstack, v, pl);
                        SaveDesign(v, slot.Itemstack);
                        slot.MarkDirty();
                        SweepOnline();
                        return Ok($"Bound the hat in {pl.PlayerName}'s hand as hat #{v.HatSerial} of {v.Name}.");
                    }
                case "reissue":
                    {
                        var v = FindVillage(target);
                        if (v == null) return Fail("No such village.");
                        if (v.LeaderUid == null) return Fail($"{v.Name} has no Kage.");
                        v.HatSerial++;
                        v.HatOwnerUid = v.LeaderUid;
                        v.HatPending = true;
                        var k = sapi.World.PlayerByUid(v.LeaderUid) as IServerPlayer;
                        if (k?.ConnectionState == EnumClientState.Playing) GivePending(k, v);
                        SweepOnline();
                        return Ok(v.HatPending ? $"Hat #{v.HatSerial} of {v.Name} waits for {v.LeaderName} to log in." : $"Gave {v.LeaderName} hat #{v.HatSerial} of {v.Name}; older hats are retired.");
                    }
                case "check":
                    {
                        var pl = target == null ? caller : FindOnline(target);
                        if (pl == null) return Fail("Player not found (must be online).");
                        int n = CheckPlayer(pl, joined: false);
                        return Ok(n == 0 ? $"Nothing to change for {pl.PlayerName}." : $"Changed {n} hat stack(s) of {pl.PlayerName}.");
                    }
                case "info":
                    {
                        var v = FindVillage(target) ?? (caller == null ? null : villages?.GetVillageOf(caller.PlayerUID));
                        if (v == null) return Fail("No such village.");
                        return Ok(Describe(v));
                    }
            }
            return Fail("Use give, claim, reissue, check or info.");
        }
    }
}
