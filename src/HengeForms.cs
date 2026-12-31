using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace ShinobiArts
{
    /// <summary>
    /// Client side of Henge (creature form).
    ///
    /// The server spawns a real, AI-less copy of the creature (so every renderer, including
    /// path-tracing mods like VSPT that only draw real world entities, can see it). On each
    /// player's screen, this system glues that copy onto the disguised player every frame
    /// (no lag or drift) and animates it from how the player moves: idle, walk, run, and the
    /// creature's sit pose while the player sits (G). The player's own body is hidden by
    /// HengeSystem; your own form is hidden in first person so it doesn't block the view.
    /// </summary>
    public class HengeForms : ModSystem, IRenderer
    {
        class Form
        {
            public Entity Puppet;
            public string Anim;
            public double LastX, LastZ;
            public bool HasLast;
            public double Speed;
            public bool Logged;
        }

        ICoreClientAPI capi;
        static ICoreClientAPI scapi;
        readonly Dictionary<long, Form> forms = new();   // by player entity id
        readonly HashSet<long> seen = new();
        bool failed;

        /// <summary>The form shown for this player (hidden in first person so it doesn't block the view).</summary>
        public static long OwnFormId;

        public static bool HideOwnFormNow(Entity e)
            => e != null && OwnFormId != 0 && e.EntityId == OwnFormId
               && scapi?.World?.Player?.CameraMode == EnumCameraMode.FirstPerson;

        public double RenderOrder => 0.1;
        public int RenderRange => 0;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            scapi = api;
            api.Event.RegisterRenderer(this, EnumRenderStage.Before, "shinobiarts-hengeforms");
            api.Event.LeaveWorld += () => { forms.Clear(); OwnFormId = 0; };
        }

        public void OnRenderFrame(float dt, EnumRenderStage stage)
        {
            if (failed || capi.World?.Player == null) return;

            // The usual case: nobody is disguised as a creature. Do nothing.
            if (forms.Count == 0)
            {
                bool any = false;
                foreach (var plr in capi.World.AllOnlinePlayers)
                {
                    if (plr.Entity != null && HengeSystem.GetCreatureCode(plr.Entity) != null && HengeSystem.IsDisguised(plr.Entity)) { any = true; break; }
                }
                if (!any) return;
            }

            try
            {
                seen.Clear();
                foreach (var plr in capi.World.AllOnlinePlayers)
                {
                    var pe = plr.Entity;
                    if (pe == null || !HengeSystem.IsDisguised(pe) || HengeSystem.GetCreatureCode(pe) == null) continue;
                    seen.Add(pe.EntityId);

                    if (!forms.TryGetValue(pe.EntityId, out var form) || form.Puppet == null || !form.Puppet.Alive)
                    {
                        var puppet = FindPuppet(capi, pe.EntityId);
                        if (puppet == null) continue; // not arrived from the server yet
                        form = new Form { Puppet = puppet };
                        forms[pe.EntityId] = form;
                        if (pe == capi.World.Player.Entity) OwnFormId = puppet.EntityId;
                    }
                    Follow(form, pe, dt);
                }

                if (forms.Count > seen.Count)
                {
                    foreach (var id in forms.Keys.Where(id => !seen.Contains(id)).ToList())
                    {
                        if (forms[id].Puppet?.EntityId == OwnFormId) OwnFormId = 0;
                        forms.Remove(id);
                    }
                }
            }
            catch (Exception ex)
            {
                failed = true;
                capi.Logger.Error("[shinobiarts] Henge creature form failed and was turned off: {0}", ex);
            }
        }

        /// <summary>The disguise worn by a player (by entity id), or null while it has not arrived from the server.</summary>
        internal static Entity FindPuppet(ICoreClientAPI capi, long playerId)
        {
            foreach (var e in capi.World.LoadedEntities.Values)
            {
                // The client builds the copy from the creature's own type (e.g. a plain chicken),
                // not as EntityDisguise, so match it by the synced caster id instead of its class.
                if (e is not EntityPlayer && e.WatchedAttributes.GetLong("casterId") == playerId) return e;
            }
            return null;
        }

        void Follow(Form f, Entity player, float dt)
        {
            var g = f.Puppet;
            var p = player.Pos;

            // Glue the creature to the player on this screen.
            g.Pos.SetPos(p.X, p.Y, p.Z);
            g.Pos.Motion.Set(p.Motion);
            float yaw = player is EntityAgent ag ? ag.BodyYaw : p.Yaw;
            g.Pos.Yaw = yaw;
            g.Pos.HeadYaw = 0;
            g.Pos.Pitch = 0;
            g.Pos.Roll = 0;
            if (g is EntityAgent ga) ga.BodyYaw = yaw;

            // Pace from movement.
            if (f.HasLast && dt > 0)
            {
                double dx = p.X - f.LastX, dz = p.Z - f.LastZ;
                double speed = Math.Sqrt(dx * dx + dz * dz) / dt;
                f.Speed += (speed - f.Speed) * Math.Min(1, dt * 8);
            }
            f.LastX = p.X; f.LastZ = p.Z; f.HasLast = true;

            bool sitting = player is EntityAgent pa && pa.Controls.FloorSitting;
            string want = sitting ? ClientAnims.First(g, "sit", "sitdown", "sitidle", "rest", "lie", "sleep", "idle")
                : f.Speed < 0.6 ? ClientAnims.First(g, "idle", "idle1", "stand")
                : f.Speed > 5.0 ? ClientAnims.First(g, "run", "sprint", "walk", "move")
                : ClientAnims.First(g, "walk", "move", "run");

            if (want != f.Anim && f.Anim != null) g.AnimManager?.StopAnimation(f.Anim);
            f.Anim = want;
            bool ok = ClientAnims.Play(g, want);

            if (!f.Logged)
            {
                f.Logged = true;
                capi.Logger.Notification("[shinobiarts] Henge form found: {0} (id {1}) wanted={2} started={3} anims=[{4}] model anims=[{5}]",
                    g.Code, g.EntityId, want, ok, string.Join(",", g.Properties.Client?.AnimationsByMetaCode?.Keys.Take(25) ?? Enumerable.Empty<string>()),
                    ClientAnims.ShapeAnimCodes(g));
            }
        }

        public override void Dispose() { forms.Clear(); }
    }
}




