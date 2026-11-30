using System;
using System.Windows.Forms;
using GTA;
using GTA.Native;

namespace AnimationMod
{
    // Superman speed + drift cho xe máy (giống clip TikTok: "Superman ON", 200+ mph, DRIFT).
    // Độc lập với Animation.cs: bỏ cùng thư mục source, build chung ra Animation.dll.
    // CHƯA TEST trên Five Star Port. Native dùng hash thô giống Animation.cs.
    public class SupermanBike : Script
    {
        // ---- chỉnh ở đây ----
        const float MaxSpeedMph = 220f;     // tốc độ tối đa
        const float AccelMps2   = 40f;      // lực tăng tốc thêm khi giữ ga (m/s^2)
        static readonly Keys[] ToggleKeys = { Keys.N, Keys.J, Keys.K, Keys.V }; // bấm phím nào cũng bật/tắt
        const bool  AutoOnWithBike = false; // true = tự bật khi lên xe máy

        // ---- control IDs ----
        const int C_ACCEL = 71, C_BRAKE = 72, C_HANDBRAKE = 76;

        // ---- native hashes ----
        const Hash N_IsControlPressed = (Hash)0xF3A21BCD95725A4A;
        const Hash N_SetVehicleForwardSpeed = (Hash)0xAB54A438726D25D5;
        const Hash N_SetVehicleReduceGrip = (Hash)0x222FF6A823D122E2;
        const Hash N_SetPedCanBeKnockedOff = (Hash)0x7A6535691B477C48;
        const Hash N_SetPedCanRagdoll = (Hash)0xB128377056A54E2A;
        const Hash N_DrawRect = (Hash)0x3A618A217E5154F0;
        const Hash N_BeginText = (Hash)0x25FBB336DF1804CB;
        const Hash N_AddTextString = (Hash)0x6C188BE134E074AA;
        const Hash N_EndText = (Hash)0xCD015E5BB0D96A57;
        const Hash N_SetTextFont = (Hash)0x66E0276CC5F6B9DA;
        const Hash N_SetTextScale = (Hash)0x07C837F9A01C34C9;
        const Hash N_SetTextColour = (Hash)0xBE6B23FFA53FB442;
        const Hash N_SetTextCentre = (Hash)0xC02F4DBFB51D988B;

        bool on, keyWas, grip;

        public SupermanBike()
        {
            Interval = 0;
            Tick += OnTick;
            Aborted += delegate { try { Restore(); } catch { } };
        }

        bool Held(int c) { return Function.Call<bool>(N_IsControlPressed, 0, c); }

        void OnTick(object sender, EventArgs e)
        {
            Ped ped = Game.Player.Character;
            Vehicle v = (ped != null && ped.Exists() && ped.IsSittingInVehicle()) ? ped.CurrentVehicle : null;
            bool onBike = v != null && v.Exists() && v.ClassType == VehicleClass.Motorcycles;

            // --- phím bật/tắt ---
            bool key = false;
            for (int i = 0; i < ToggleKeys.Length; i++) if (Game.IsKeyPressed(ToggleKeys[i])) key = true;
            if (key && !keyWas) Toggle();
            keyWas = key;
            if (AutoOnWithBike && onBike && !on) on = true;

            if (Game.GameTime < noticeUntil) Text(on ? "Superman ON" : "Superman OFF", 0.5f, 0.12f, 0.6f, true, true);
            if (!on) return;
            if (!onBike || ped.IsDead || v.IsDead) { Restore(); if (!onBike) on = on && AutoOnWithBike; return; }

            // --- không bị văng / ngã ragdoll ---
            Function.Call(N_SetPedCanBeKnockedOff, ped, 1);
            Function.Call(N_SetPedCanRagdoll, ped, false);

            float dt = Game.LastFrameTime;
            float maxMps = MaxSpeedMph / 2.23694f;
            float spd = v.Speed;
            bool gas = Held(C_ACCEL), brake = Held(C_BRAKE), hand = Held(C_HANDBRAKE);

            // --- tăng tốc kiểu Superman: giữ ga là đẩy thêm tốc độ ---
            if (gas && !brake && !hand && spd < maxMps && v.IsOnAllWheels)
                Function.Call(N_SetVehicleForwardSpeed, v, Math.Min(maxMps, spd + AccelMps2 * dt));

            // --- drift: giữ phanh tay thì giảm độ bám đường ---
            bool wantGrip = hand && spd > 8f;
            if (wantGrip != grip) { Function.Call(N_SetVehicleReduceGrip, v, wantGrip); grip = wantGrip; }

            // --- HUD ---
            int mph = (int)(v.Speed * 2.23694f);
            Rect(0.86f, 0.90f, 0.15f, 0.07f, 0, 0, 0, 150);
            Text((grip ? "DRIFT  " : "") + mph + " mph", 0.86f, 0.885f, 0.55f, true, true);
            Text("Superman ON", 0.08f, 0.70f, 0.30f, false, false);
        }

        int noticeUntil;
        void Toggle()
        {
            on = !on;
            noticeUntil = Game.GameTime + 2000;
            if (!on) Restore();
        }

        void Restore()
        {
            try
            {
                Ped p = Game.Player.Character;
                if (p != null && p.Exists())
                {
                    Function.Call(N_SetPedCanBeKnockedOff, p, 0);
                    Function.Call(N_SetPedCanRagdoll, p, true);
                    if (p.CurrentVehicle != null && p.CurrentVehicle.Exists())
                        Function.Call(N_SetVehicleReduceGrip, p.CurrentVehicle, false);
                }
            }
            catch { }
            grip = false;
        }

        void Rect(float x, float y, float w, float h, int r, int g, int b, int a) { Function.Call(N_DrawRect, x, y, w, h, r, g, b, a); }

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
