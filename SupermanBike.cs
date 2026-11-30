using System;
using System.Globalization;
using System.Windows.Forms;
using GTA;
using GTA.Native;

namespace AnimationMod
{
    // Nằm kiểu Superman bay trên xe máy + chạy nhanh + drift. Một file, độc lập.
    // Thử animation bay của Superman trước; nếu game không nạp được thì tự chuyển sang anim nằm có sẵn.
    // Phím:  N = bật/tắt
    //        V = đổi animation kế tiếp (hiện tên trên màn hình)
    //        J / K = hạ / nâng người (giữ để chỉnh)
    //        B = bật/tắt tăng tốc
    //        (nếu bind thêm được) H / Y = lùi / tiến,  I / U = ngửa / chúi
    // CHƯA TEST.
    public class SupermanBike : Script
    {
        const Keys KeyToggle = Keys.N, KeyDown = Keys.J, KeyUp = Keys.K, KeyNext = Keys.V, KeySpeed = Keys.B;
        const Keys KeyBack = Keys.H, KeyFwd = Keys.Y, KeyPitchDn = Keys.I, KeyPitchUp = Keys.U;

        // { dict, clip, nhãn }.  Dict của gói Superman = tên file .ycd bỏ đuôi; clip = bỏ "export@".
        static readonly string[][] Anims = new string[][]
        {
            new[] { "export@nib@super@basicflight_fast_superpose1",         "nib@super@basicflight_fast_superpose1",         "superpose 1" },
            new[] { "export@nib@super@basicflight_fast_superpose2",         "nib@super@basicflight_fast_superpose2",         "superpose 2" },
            new[] { "export@nib@super@basicflight_fast_superpose3",         "nib@super@basicflight_fast_superpose3",         "superpose 3" },
            new[] { "export@nib@super@basicflight_fast_superpose4",         "nib@super@basicflight_fast_superpose4",         "superpose 4" },
            new[] { "export@nib@super@basicflight_hyper_up_superpose1",     "nib@super@basicflight_hyper_up_superpose1",     "hyper up 1" },
            new[] { "export@nib@super@basicflight_hyper_up_superpose2",     "nib@super@basicflight_hyper_up_superpose2",     "hyper up 2" },
            new[] { "export@nib@super@basicflight_idle_superpose",          "nib@super@basicflight_idle_superpose",          "idle 1" },
            new[] { "export@nib@super@basicflight_idle_superpose2",         "nib@super@basicflight_idle_superpose2",         "idle 2" },
            new[] { "export@nib@super@basicflight_idle_arms_superpose",     "nib@super@basicflight_idle_arms_superpose",     "idle arms 1" },
            new[] { "export@nib@super@basicflight_idle_arms_superpose2",    "nib@super@basicflight_idle_arms_superpose2",    "idle arms 2" },
            new[] { "export@nib@super@basicflight_fast_botharmsback_down",  "nib@super@basicflight_fast_botharmsback_down",  "arms back down" },
            new[] { "export@nib@super@basicflight_fast_handsonback",        "nib@super@basicflight_fast_handsonback",        "hands on back" },
            new[] { "export@nib@super@basicflight_fast_armspointingahead",  "nib@super@basicflight_fast_armspointingahead",  "arms pointing ahead 1" },
            new[] { "export@nib@super@basicflight_fast_armspointingahead2", "nib@super@basicflight_fast_armspointingahead2", "arms pointing ahead 2" },
            new[] { "export@nib@super@basicflight_hyper_up_botharmsahead",  "nib@super@basicflight_hyper_up_botharmsahead",  "hyper both arms ahead" },
            new[] { "amb@world_human_sunbathe@male@front@base",             "base",                                          "game: sunbathe" },
        };

        const int LoadTimeoutMs = 3000;
        const float MaxSpeedMph = 220f;
        const float AccelMps2 = 40f;
        const int C_ACCEL = 71, C_BRAKE = 72, C_HANDBRAKE = 76;

        const Hash N_RequestAnimDict = (Hash)0xD3BD40951412FEF6;
        const Hash N_HasAnimDictLoaded = (Hash)0xD031A9162D01088C;
        const Hash N_RemoveAnimDict = (Hash)0xF66A602F829E2A06;
        const Hash N_TaskPlayAnim = (Hash)0xEA47FE3719165B94;
        const Hash N_StopAnimTask = (Hash)0x97FF36A1D40EA00A;
        const Hash N_IsEntityPlayingAnim = (Hash)0x1F0B79228E461EC9;
        const Hash N_DoesEntityExist = (Hash)0x7239B21A38F536BA;
        const Hash N_ClonePed = (Hash)0xEF29A16337FACADB;
        const Hash N_SetEntityVisible = (Hash)0xEA1C610A04DB6BBB;
        const Hash N_AttachEntityToEntity = (Hash)0x6B9BBD38AB0796DF;
        const Hash N_SetEntityCollision = (Hash)0x1A9205C1B9EE827F;
        const Hash N_SetEntityInvincible = (Hash)0x3882114BDE571AD4;
        const Hash N_BlockNonTempEvents = (Hash)0x9F8AA94D6D97DBF4;
        const Hash N_SetPedCanRagdoll = (Hash)0xB128377056A54E2A;
        const Hash N_IsControlPressed = (Hash)0xF3A21BCD95725A4A;
        const Hash N_SetVehicleForwardSpeed = (Hash)0xAB54A438726D25D5;
        const Hash N_SetVehicleReduceGrip = (Hash)0x222FF6A823D122E2;
        const Hash N_SetPedCanBeKnockedOff = (Hash)0x7A6535691B477C48;
        const Hash N_BeginText = (Hash)0x25FBB336DF1804CB;
        const Hash N_AddTextString = (Hash)0x6C188BE134E074AA;
        const Hash N_EndText = (Hash)0xCD015E5BB0D96A57;
        const Hash N_SetTextFont = (Hash)0x66E0276CC5F6B9DA;
        const Hash N_SetTextScale = (Hash)0x07C837F9A01C34C9;
        const Hash N_SetTextColour = (Hash)0xBE6B23FFA53FB442;
        const Hash N_SetTextCentre = (Hash)0xC02F4DBFB51D988B;

        // chỉnh riêng cho từng anim: x, y, z, pitch, roll, yaw
        readonly float[][] tune;

        bool lieOn, speedOn = true, grip, toggleWas, nextWas, speedWas;
        int clone, lieSince, noticeUntil, nextRepeat, animIdx, tries, nextPlayTry;
        string activeDict;     // dict đã nạp được (null = chưa)
        string notice = "";

        public SupermanBike()
        {
            tune = new float[Anims.Length][];
            for (int i = 0; i < tune.Length; i++) tune[i] = new float[] { 0f, -0.05f, 1.15f, 0f, 0f, 0f };
            Interval = 0;
            Tick += OnTick;
            Aborted += delegate { try { StopLie(); } catch { } };
        }

        bool Exists(int h) { return h != 0 && Function.Call<bool>(N_DoesEntityExist, h); }
        bool Held(int c) { return Function.Call<bool>(N_IsControlPressed, 0, c); }
        void Notice(string s) { notice = s; noticeUntil = Game.GameTime + 2500; }

        void OnTick(object sender, EventArgs e)
        {
            Ped ped = Game.Player.Character;
            Vehicle v = (ped != null && ped.Exists() && ped.IsSittingInVehicle()) ? ped.CurrentVehicle : null;
            bool onBike = v != null && v.Exists() && v.ClassType == VehicleClass.Motorcycles;

            bool t = Game.IsKeyPressed(KeyToggle);
            if (t && !toggleWas)
            {
                if (lieOn) { StopLie(); Notice("Lie OFF"); }
                else if (onBike) StartLie(ped);
                else Notice("Len xe may truoc");
            }
            toggleWas = t;

            bool nx = Game.IsKeyPressed(KeyNext);
            if (nx && !nextWas && lieOn) SwitchAnim((animIdx + 1) % Anims.Length);
            nextWas = nx;

            bool sp = Game.IsKeyPressed(KeySpeed);
            if (sp && !speedWas) { speedOn = !speedOn; Notice(speedOn ? "Speed ON" : "Speed OFF"); }
            speedWas = sp;

            if (lieOn)
            {
                if (!onBike || ped.IsDead || v.IsDead) StopLie();
                else
                {
                    TuneKeys(v);
                    MaintainLie(ped);
                    RideBoost(ped, v);
                }
            }

            if (Game.GameTime < noticeUntil) Text(notice, 0.5f, 0.12f, 0.5f, true, true);
        }

        // ---------- chỉnh tư thế ----------
        void TuneKeys(Vehicle v)
        {
            if (Game.GameTime < nextRepeat) return;
            float dz = 0f, dy = 0f, dp = 0f;
            if (Game.IsKeyPressed(KeyDown)) dz -= 0.02f;
            if (Game.IsKeyPressed(KeyUp)) dz += 0.02f;
            if (Game.IsKeyPressed(KeyBack)) dy -= 0.02f;
            if (Game.IsKeyPressed(KeyFwd)) dy += 0.02f;
            if (Game.IsKeyPressed(KeyPitchDn)) dp -= 2f;
            if (Game.IsKeyPressed(KeyPitchUp)) dp += 2f;
            if (dz == 0f && dy == 0f && dp == 0f) return;
            float[] t = tune[animIdx];
            t[2] += dz; t[1] += dy; t[3] += dp;
            nextRepeat = Game.GameTime + 100;
            ApplyAttach(v);
            Notice(Anims[animIdx][2] + "  z " + t[2].ToString("0.00", CultureInfo.InvariantCulture)
                 + "  y " + t[1].ToString("0.00", CultureInfo.InvariantCulture)
                 + "  pitch " + ((int)t[3]));
        }

        // ---------- tư thế (clone gắn vào xe) ----------
        void StartLie(Ped ped)
        {
            int h = 0;
            try { h = Function.Call<int>(N_ClonePed, ped, 0.0f, false, false); } catch { }
            if (!Exists(h)) { Notice("Clone failed"); return; }
            clone = h;
            Function.Call(N_SetEntityInvincible, h, true);
            Function.Call(N_BlockNonTempEvents, h, true);
            Function.Call(N_SetPedCanRagdoll, h, false);
            Function.Call(N_SetEntityCollision, h, false, false);
            Function.Call(N_SetEntityVisible, ped, false, false);
            lieOn = true; activeDict = null; lieSince = Game.GameTime;
            ApplyAttach(ped.CurrentVehicle);
            Notice("Lie ON: " + Anims[animIdx][2]);
        }

        void ApplyAttach(Vehicle v)
        {
            if (!Exists(clone) || v == null || !v.Exists()) return;
            float[] t = tune[animIdx];
            // rotation order: x = pitch, y = roll, z = yaw
            Function.Call(N_AttachEntityToEntity, clone, v.Handle, 0, t[0], t[1], t[2], t[3], t[4], t[5], false, false, false, true, 2, true);
        }

        // Tên clip trong .ycd không đọc được từ ngoài, nên thử vài cách đặt tên.
        static string[] Clips(string[] a)
        {
            if (!a[0].StartsWith("export@", StringComparison.OrdinalIgnoreCase)) return new[] { a[1] };
            string bare = a[1].StartsWith("nib@super@") ? a[1].Substring(10) : a[1];
            return new[] { a[1], "export@" + a[1], bare };
        }

        void FallbackToGame(string why)
        {
            ReleaseAnim();
            animIdx = Anims.Length - 1;
            lieSince = Game.GameTime; tries = 0;
            ApplyAttach(Game.Player.Character.CurrentVehicle);
            Notice(why + " -> anim game");
        }

        void ReleaseAnim()
        {
            if (activeDict != null)
            {
                if (Exists(clone)) foreach (string c in Clips(Anims[animIdx])) Function.Call(N_StopAnimTask, clone, activeDict, c, 2.0f);
                Function.Call(N_RemoveAnimDict, activeDict);
                activeDict = null;
            }
        }

        void SwitchAnim(int idx)
        {
            ReleaseAnim();
            animIdx = idx;
            lieSince = Game.GameTime;
            ApplyAttach(Game.Player.Character.CurrentVehicle);
            Notice("Anim: " + Anims[animIdx][2]);
        }

        void MaintainLie(Ped ped)
        {
            if (!Exists(clone)) { StopLie(); return; }
            Function.Call(N_SetEntityVisible, ped, false, false);

            string[] a = Anims[animIdx];
            if (activeDict == null)
            {
                string d1 = a[0];
                string d2 = d1.StartsWith("export@", StringComparison.OrdinalIgnoreCase) ? d1.Substring(7) : null;
                Function.Call(N_RequestAnimDict, d1);
                if (Function.Call<bool>(N_HasAnimDictLoaded, d1)) activeDict = d1;
                else if (d2 != null)
                {
                    Function.Call(N_RequestAnimDict, d2);
                    if (Function.Call<bool>(N_HasAnimDictLoaded, d2)) activeDict = d2;
                }
                if (activeDict == null)
                {
                    if (Game.GameTime - lieSince > LoadTimeoutMs)
                    {
                        // dict không nạp được: DLC chưa được game mount -> về anim có sẵn
                        if (animIdx != Anims.Length - 1) FallbackToGame("DLC khong nap duoc (" + a[2] + ")");
                    }
                    return;
                }
                tries = 0; nextPlayTry = 0;
                Notice("Nap OK: " + a[2]);
            }

            string[] cl = Clips(a);
            for (int i = 0; i < cl.Length; i++)
                if (Function.Call<bool>(N_IsEntityPlayingAnim, clone, activeDict, cl[i], 3)) { tries = 0; return; }

            if (Game.GameTime < nextPlayTry) return;
            if (tries >= cl.Length * 2)
            {
                if (animIdx != Anims.Length - 1) FallbackToGame("Dict OK nhung clip khong chay (" + a[2] + ")");
                return;
            }
            Function.Call(N_TaskPlayAnim, clone, activeDict, cl[tries % cl.Length], 8.0f, -8.0f, -1, 1, 0.0f, false, false, false);
            tries++;
            nextPlayTry = Game.GameTime + 700;
        }

        void StopLie()
        {
            ReleaseAnim();
            if (clone != 0)
            {
                try
                {
                    if (Exists(clone))
                    {
                        Function.Call(N_SetEntityVisible, clone, false, false);
                        Entity ce = Entity.FromHandle(clone);
                        if (ce != null) ce.Delete();
                    }
                }
                catch { }
                clone = 0;
            }
            try
            {
                Ped p = Game.Player.Character;
                if (p != null && p.Exists())
                {
                    Function.Call(N_SetEntityVisible, p, true, false);
                    Function.Call(N_SetPedCanBeKnockedOff, p, 0);
                    Function.Call(N_SetPedCanRagdoll, p, true);
                    if (p.CurrentVehicle != null && p.CurrentVehicle.Exists())
                        Function.Call(N_SetVehicleReduceGrip, p.CurrentVehicle, false);
                }
            }
            catch { }
            grip = false;
            lieOn = false;
        }

        // ---------- tăng tốc + drift ----------
        void RideBoost(Ped ped, Vehicle v)
        {
            Function.Call(N_SetPedCanBeKnockedOff, ped, 1);
            Function.Call(N_SetPedCanRagdoll, ped, false);
            if (!speedOn) return;

            float dt = Game.LastFrameTime;
            float maxMps = MaxSpeedMph / 2.23694f;
            float spd = v.Speed;
            bool gas = Held(C_ACCEL), brake = Held(C_BRAKE), hand = Held(C_HANDBRAKE);

            if (gas && !brake && !hand && spd < maxMps && v.IsOnAllWheels)
                Function.Call(N_SetVehicleForwardSpeed, v, Math.Min(maxMps, spd + AccelMps2 * dt));

            bool wantGrip = hand && spd > 8f;
            if (wantGrip != grip) { Function.Call(N_SetVehicleReduceGrip, v, wantGrip); grip = wantGrip; }
        }

        void Text(string s, float x, float y, float scale, bool centre, bool bold)
        {
            Function.Call(N_BeginText, "STRING");
            Function.Call(N_AddTextString, s);
            Function.Call(N_SetTextFont, bold ? 4 : 0);
            Function.Call(N_SetTextScale, 0.0f, scale);
            Function.Call(N_SetTextCentre, centre);
            Function.Call(N_SetTextColour, 255, 255, 255, 255);
            Function.Call(N_EndText, x, y);
        }
    }
}
