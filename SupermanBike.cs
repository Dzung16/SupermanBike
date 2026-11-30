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
        const Keys  ToggleKey   = Keys.V;   // phím bật/tắt (bàn phím)
        const bool  AutoOnWithBike = false; // true = tự bật khi lên xe máy
        const float BtnX = 0.93f, BtnY = 0.49f, BtnW = 0.055f, BtnH = 0.075f; // nút cảm ứng "SUPER"

        // ---- control IDs ----
        const int C_ACCEL = 71, C_BRAKE = 72, C_HANDBRAKE = 76;
        const int CURSOR_X = 239, CURSOR_Y = 240, CURSOR_ACCEPT = 237;

        // ---- native hashes ----
        const Hash N_IsControlPressed = (Hash)0xF3A21BCD95725A4A;
        const Hash N_IsDisabledControlJustPressed = (Hash)0x91AEF906BCA88877;
        const Hash N_GetDisabledControlNormal = (Hash)0x11E65974A982637C;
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

            // --- nút cảm ứng + phím ---
            DrawButton();
            bool key = Game.IsKeyPressed(ToggleKey);
            if (key && !keyWas) Toggle();
            keyWas = key;
            if (AutoOnWithBike && onBike && !on) on = true;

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

        void Toggle()
        {
            on = !on;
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

        void DrawButton()
        {
            Rect(BtnX, BtnY, BtnW, BtnH, on ? 255 : 30, on ? 90 : 30, on ? 40 : 30, 150);
            Text("SUPER", BtnX, BtnY - 0.012f, 0.26f, true, true);
            float mx = Function.Call<float>(N_GetDisabledControlNormal, 0, CURSOR_X);
            float my = Function.Call<float>(N_GetDisabledControlNormal, 0, CURSOR_Y);
            bool click = Function.Call<bool>(N_IsDisabledControlJustPressed, 0, CURSOR_ACCEPT);
            if (click && Math.Abs(mx - BtnX) <= BtnW / 2 && Math.Abs(my - BtnY) <= BtnH / 2) Toggle();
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
