using System;
using System.Text;
using System.Text.RegularExpressions;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// The tag the mod writes into a parcel claim's description. Both sides can read it, so the client knows the
    /// parcel id, kind and current pass serial of a claim without any extra sync.
    /// Format: [sa:parcel:&lt;id&gt;:v&lt;village&gt;:&lt;c|h|x&gt;:s&lt;serial&gt;] (c = clan land, h = home, x = communal).
    /// </summary>
    public static class ParcelClaimTag
    {
        public static readonly Regex Regex = new Regex(@"\[sa:parcel:(\d+):v(\d+):([chx]):s(\d+)\]");

        public static string Make(Parcel p)
        {
            char k = p.Kind == ParcelKind.Clan ? 'c' : p.Kind == ParcelKind.Home ? 'h' : 'x';
            return $"[sa:parcel:{p.Id}:v{p.VillageId}:{k}:s{p.PassSerial}]";
        }

        public static bool TryParse(string description, out int parcelId, out char kind, out int serial)
        {
            parcelId = 0; kind = ' '; serial = 0;
            if (description == null) return false;
            var m = Regex.Match(description);
            if (!m.Success) return false;
            parcelId = int.Parse(m.Groups[1].Value);
            kind = m.Groups[3].Value[0];
            serial = int.Parse(m.Groups[4].Value);
            return true;
        }
    }

    /// <summary>
    /// Permit pass: a paper token a Kage or clan head issues for one communal parcel. Anyone carrying a valid
    /// pass in their hotbar or backpack may open doors and use blocks in that parcel. Checked on server and client through
    /// OnTestBlockAccessClaim, so the client predicts the same result as the server.
    /// </summary>
    public class PermitPassSystem : ModSystem
    {
        public const string BlankCode = "permitpass-blank";
        public const string IssuedCode = "permitpass-issued";

        public override void Start(ICoreAPI api)
        {
            api.RegisterItemClass("ShinobiPermitPass", typeof(ItemPermitPass));
            api.Event.OnTestBlockAccessClaim += OnTestClaim;
        }

        static EnumWorldAccessResponse OnTestClaim(IPlayer player, BlockSelection blockSel, EnumBlockAccessFlags accessType, ref string claimant, LandClaim claim, EnumWorldAccessResponse response)
        {
            if (response != EnumWorldAccessResponse.LandClaimed || claim == null || player == null) return response;
            if (accessType == EnumBlockAccessFlags.BuildOrBreak) return response;
            if (!ParcelClaimTag.TryParse(claim.Description, out int parcelId, out char kind, out int serial) || kind != 'x') return response;
            if (FindValidPass(player, parcelId, serial) != null)
            {
                claimant = null;
                return EnumWorldAccessResponse.Granted;
            }
            return response;
        }

        /// <summary>A pass for this parcel and serial that has not expired, carried by the player; or null.</summary>
        public static ItemStack FindValidPass(IPlayer player, int parcelId, int serial)
        {
            var inv = player?.InventoryManager;
            if (inv == null) return null;
            foreach (string name in new[] { GlobalConstants.hotBarInvClassName, GlobalConstants.backpackInvClassName })
            {
                var inventory = inv.GetOwnInventory(name);
                if (inventory == null) continue;
                foreach (var slot in inventory)
                {
                    var st = slot?.Itemstack;
                    if (st?.Collectible is not ItemPermitPass || st.Collectible.Code?.Path != IssuedCode) continue;
                    if (st.Attributes.GetInt("parcel") != parcelId || st.Attributes.GetInt("serial") != serial) continue;
                    long exp = st.Attributes.GetLong("expires");
                    if (exp != 0 && exp < DateTime.UtcNow.Ticks) continue;
                    return st;
                }
            }
            return null;
        }

        /// <summary>Writes the pass details onto an issued pass stack.</summary>
        public static void Stamp(ItemStack stack, Parcel p, string parcelLabel, string villageName, string issuer, int days)
        {
            stack.Attributes.SetInt("parcel", p.Id);
            stack.Attributes.SetInt("serial", p.PassSerial);
            stack.Attributes.SetString("parcelname", parcelLabel);
            stack.Attributes.SetString("villagename", villageName ?? "");
            stack.Attributes.SetString("issuer", issuer ?? "");
            stack.Attributes.SetLong("expires", days > 0 ? DateTime.UtcNow.AddDays(days).Ticks : 0);
        }
    }

    public class ItemPermitPass : Item
    {
        bool Issued => Variant?["state"] == "issued";

        public override string GetHeldItemName(ItemStack itemStack)
        {
            string name = itemStack?.Attributes?.GetString("parcelname");
            if (!Issued || string.IsNullOrEmpty(name)) return base.GetHeldItemName(itemStack);
            return base.GetHeldItemName(itemStack) + ": " + name;
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            var st = inSlot?.Itemstack;
            if (!Issued || st == null) return;
            dsc.AppendLine();
            string village = st.Attributes.GetString("villagename");
            dsc.AppendLine($"Entry to {st.Attributes.GetString("parcelname") ?? "?"}{(string.IsNullOrEmpty(village) ? "" : ", " + village)}");
            if (st.Attributes.GetString("issuer") is string issuer && issuer.Length > 0) dsc.AppendLine($"Issued by {issuer}");
            long exp = st.Attributes.GetLong("expires");
            if (exp == 0) dsc.AppendLine("Never expires");
            else if (exp < DateTime.UtcNow.Ticks) dsc.AppendLine("Expired");
            else dsc.AppendLine($"Valid until {new DateTime(exp, DateTimeKind.Utc).ToLocalTime():yyyy-MM-dd HH:mm}");
            if (withDebugInfo) dsc.AppendLine($"Parcel #{st.Attributes.GetInt("parcel")}, serial {st.Attributes.GetInt("serial")}");
        }
    }
}
