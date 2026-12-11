using System;
using System.Text;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Client to server: the option picked in the hitai-ate dialog (a wear style or "slash").</summary>
    [ProtoContract]
    public class HitaiateEngravePacket
    {
        [ProtoMember(1)]
        public string Choice;
    }

    /// <summary>
    /// Changes a held hitai-ate on request: switches how it is worn, or slashes a stamped village emblem.
    /// </summary>
    public class HitaiateEngravingSystem : ModSystem
    {
        public const string ChannelName = "shinobiarts-hitaiate";

        public const string Plain = "plain";

        public const string SlashSuffix = "-slashed";

        private ICoreClientAPI capi;

        private IClientNetworkChannel clientChannel;

        private GuiDialogHitaiate dialog;

        public static readonly string[] WearStyles = new[] { "forehead", "eye", "top", "neck", "arm", "waist" };

        /// <summary>Prefix of a packet choice that changes the wear style ("wear:neck").</summary>
        public const string WearPrefix = "wear:";

        public override void Start(ICoreAPI api)
        {
            api.Network.RegisterChannel(ChannelName).RegisterMessageType<HitaiateEngravePacket>();
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            api.Network.GetChannel(ChannelName).SetMessageHandler<HitaiateEngravePacket>((player, p) => OnEngrave(api, player, p));
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            clientChannel = api.Network.GetChannel(ChannelName);
        }

        /// <summary>True for a Shinobi Arts headband, in its forehead form or any other wear style.</summary>
        public static bool IsHitaiate(CollectibleObject c)
        {
            if (c?.Code?.Domain == ChakraSystem.ChannelName)
            {
                if (!c.Code.Path.StartsWith("hitaiate-"))
                {
                    return c.Code.Path.StartsWith("hitaiatestyle-");
                }
                return true;
            }
            return false;
        }

        /// <summary>Wear style of a headband item; items without the variant are worn on the forehead.</summary>
        public static string WearOf(CollectibleObject c)
        {
            return c?.Variant["wear"] ?? "forehead";
        }

        /// <summary>Item code for a headband: "hitaiate-" codes on the forehead, "hitaiatestyle-" codes for the other wear styles.</summary>
        public static string CodeFor(string cloth, string symbol, string wear)
        {
            return wear == "forehead" ? "hitaiate-" + cloth + "-" + symbol : $"hitaiatestyle-{cloth}-{symbol}-{wear}";
        }

        /// <summary>Client: opens the options dialog for a held headband.</summary>
        public void OpenFor(ItemStack stack)
        {
            if (capi != null && stack != null && IsHitaiate(stack.Collectible))
            {
                string symbol = stack.Collectible.Variant["symbol"] ?? Plain;
                dialog?.TryClose();
                dialog = new GuiDialogHitaiate(capi, symbol == Plain, symbol, WearOf(stack.Collectible), (string choice) =>
                {
                    clientChannel.SendPacket(new HitaiateEngravePacket
                    {
                        Choice = choice
                    });
                });
                dialog.TryOpen();
            }
        }

        /// <summary>Server: swaps the held headband for the item with the picked wear style or the slashed emblem.</summary>
        private static void OnEngrave(ICoreServerAPI sapi, IServerPlayer player, HitaiateEngravePacket p)
        {
            ItemSlot slot = player?.InventoryManager?.ActiveHotbarSlot;
            CollectibleObject headband = slot?.Itemstack?.Collectible;
            if (!IsHitaiate(headband) || string.IsNullOrEmpty(p?.Choice))
            {
                return;
            }
            string cloth = headband.Variant["cloth"];
            string currentSymbol = headband.Variant["symbol"] ?? Plain;
            string wear = WearOf(headband);
            string symbol;
            if (p.Choice.StartsWith(WearPrefix))
            {
                string newWear = p.Choice.Substring(WearPrefix.Length);
                if (!MemoryExtensions.Contains(WearStyles, newWear) || newWear == wear)
                {
                    return;
                }
                symbol = currentSymbol;
                wear = newWear;
            }
            else if (p.Choice == "slash")
            {
                // Village emblems are stamped with a die; only a stamped headband can be slashed.
                if (currentSymbol != "stamped")
                {
                    return;
                }
                symbol = "slashed";
            }
            else
            {
                return;
            }
            Item item = sapi.World.GetItem(new AssetLocation(ChakraSystem.ChannelName, CodeFor(cloth, symbol, wear)));
            if (item != null)
            {
                // Keep the stack's attributes (village emblem, serial) on the new item.
                ItemStack replacement = new ItemStack(item, slot.StackSize)
                {
                    Attributes = slot.Itemstack.Attributes.Clone()
                };
                slot.Itemstack = replacement;
                slot.MarkDirty();
                if (p.Choice.StartsWith(WearPrefix))
                {
                    sapi.World.PlaySoundAt(new AssetLocation("game:sounds/player/clothing"), player.Entity, null, randomizePitch: true, 8f);
                }
                else
                {
                    sapi.World.PlaySoundAt(new AssetLocation("game:sounds/block/plate"), player.Entity, null, randomizePitch: true, 8f);
                }
            }
        }
    }

    /// <summary>Headband options dialog: wear style buttons, then the village emblem section.</summary>
    public class GuiDialogHitaiate : GuiDialog
    {
        private readonly bool blank;

        private readonly string current;

        private readonly string wear;

        private readonly Action<string> onPick;

        public override string ToggleKeyCombinationCode => null;
        public override bool PrefersUngrabbedMouse => true;
        public override bool DisableMouseGrab => true;

        private bool slashed
        {
            get
            {
                if (current != null)
                {
                    return current == "slashed";
                }
                return false;
            }
        }

        public GuiDialogHitaiate(ICoreClientAPI capi, bool blank, string current, string wear, Action<string> onPick)
            : base(capi)
        {
            this.wear = wear;
            this.blank = blank;
            this.current = current;
            this.onPick = onPick;
        }

        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            Compose();
        }

        private void Compose()
        {
            const double W = 480.0;
            const double Gap = 8.0;
            ElementBounds dialogBounds = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            ElementBounds bgBounds = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bgBounds.BothSizing = ElementSizing.FitToChildren;
            GuiComposer composer = capi.Gui.CreateCompo(HitaiateEngravingSystem.ChannelName, dialogBounds).AddShadedDialogBG(bgBounds)
                .AddDialogTitleBar(Lang.Get("shinobiarts:hitaiate-options-title"), () => { TryClose(); })
                .BeginChildElements(bgBounds);
            double y = 34.0;

            // Wear styles first.
            composer.AddStaticText(Lang.Get("shinobiarts:hitaiate-wear-label"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0.0, y, W, 24.0));
            y += 28.0;
            // Three buttons per row.
            double bw = (W - 2 * Gap) / 3.0;
            string[] wearStyles = HitaiateEngravingSystem.WearStyles;
            for (int i = 0; i < wearStyles.Length; i++)
            {
                string w = wearStyles[i];
                string label = Lang.Get("shinobiarts:hitaiate-wear-" + w);
                if (w == wear)
                {
                    label = "> " + label + " <";
                }
                double x = (i % 3) * (bw + Gap);
                double by = y + (i / 3) * 42.0;
                composer.AddButton(label, () => Pick(HitaiateEngravingSystem.WearPrefix + w), ElementBounds.Fixed(x, by, bw, 34.0), CairoFont.ButtonText().WithFontSize(18f), EnumButtonStyle.Normal, "wear-" + w);
            }
            y += (wearStyles.Length + 2) / 3 * 42.0 + 14.0;

            // Village section last.
            if (blank)
            {
                composer.AddStaticText(Lang.Get("shinobiarts:hitaiate-blank-info"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0.0, y, W, 44.0));
                y += 50.0;
            }
            else if (slashed)
            {
                composer.AddStaticText(Lang.Get("shinobiarts:hitaiate-slashed-info"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0.0, y, W, 44.0));
                y += 50.0;
            }
            else
            {
                composer.AddStaticText(Lang.Get("shinobiarts:hitaiate-slash-title"), CairoFont.WhiteSmallText().WithWeight(Cairo.FontWeight.Bold), ElementBounds.Fixed(0.0, y, W, 24.0));
                y += 26.0;
                composer.AddStaticText(Lang.Get("shinobiarts:hitaiate-slash-text"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0.0, y, W, 44.0));
                y += 48.0;
                composer.AddButton(Lang.Get("shinobiarts:hitaiate-slash-confirm"), () => Pick("slash"), ElementBounds.Fixed(0.0, y, W, 34.0), EnumButtonStyle.Normal, "slash");
                y += 42.0;
            }
            composer.AddButton(Lang.Get("shinobiarts:hitaiate-cancel"), () => TryClose(), ElementBounds.Fixed(0.0, y + 4.0, W, 34.0), EnumButtonStyle.Normal, "cancel");
            SingleComposer = composer.EndChildElements().Compose();
        }

        bool Pick(string choice)
        {
            onPick?.Invoke(choice);
            TryClose();
            return true;
        }
    }

    /// <summary>Headband item behaviour: sneak + right click opens the options dialog; adds emblem info to the tooltip.</summary>
    public class BehaviorHitaiateSymbol : CollectibleBehavior
    {
        public BehaviorHitaiateSymbol(CollectibleObject collObj) : base(collObj) { }

        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handHandling, ref EnumHandling handling)
        {
            if (!firstEvent || !byEntity.Controls.ShiftKey) return;
            handHandling = EnumHandHandling.PreventDefault;
            handling = EnumHandling.PreventSubsequent;
            if (byEntity.World.Api is ICoreClientAPI capi && !slot.Empty)
            {
                capi.ModLoader.GetModSystem<HitaiateEngravingSystem>()?.OpenFor(slot.Itemstack);
            }
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            string symbol = collObj.Variant["symbol"] ?? HitaiateEngravingSystem.Plain;
            ItemStack stack = inSlot?.Itemstack;
            if (symbol != HitaiateEngravingSystem.Plain && stack != null && HeadbandSystem.TryGetEmblem(stack, out int village, out int rev))
            {
                string name = HeadbandSystem.Client?.NameOf(village) ?? stack.Attributes.GetString(HeadbandSystem.AttrVName);
                dsc.AppendLine(Lang.Get("shinobiarts:hitaiate-emblem-of", string.IsNullOrEmpty(name) ? Lang.Get("shinobiarts:hitaiate-unknown-village") : name));
                if (world.Side == EnumAppSide.Client && HeadbandSystem.Client?.ClientVerdict(stack) is string verdict)
                {
                    dsc.AppendLine(verdict);
                }
                if (withDebugInfo)
                {
                    dsc.AppendLine($"Village {village}, emblem v{rev}, serial {stack.Attributes.GetString(HeadbandSystem.AttrSerial)}");
                }
            }
            if (symbol == HitaiateEngravingSystem.Plain)
            {
                dsc.AppendLine(Lang.Get("shinobiarts:hitaiate-blank-help"));
            }
            else if (symbol == "slashed")
            {
                dsc.AppendLine(Lang.Get("shinobiarts:hitaiate-slashed-info"));
            }
            else
            {
                dsc.AppendLine(Lang.Get("shinobiarts:hitaiate-engraved-help"));
            }
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot, ref EnumHandling handling)
        {
            string symbol = collObj.Variant["symbol"] ?? HitaiateEngravingSystem.Plain;
            return new[]
            {
                new WorldInteraction
                {
                    ActionLangCode = ((symbol == HitaiateEngravingSystem.Plain) ? "shinobiarts:heldhelp-hitaiate-wear" : (symbol == "slashed" ? "shinobiarts:heldhelp-hitaiate-wear" : "shinobiarts:heldhelp-slash")),
                    MouseButton = EnumMouseButton.Right,
                    HotKeyCode = "sneak"
                }
            };
        }
    }
}
