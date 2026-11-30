using System;
using System.Globalization;
using System.Windows.Forms;
using GTA;
using GTA.Native;
using NativeUI;
using System.Collections.Generic;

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
        const Keys KeyToggle = Keys.N, KeySpeed = Keys.B, KeyMenu = Keys.F7;
        const int C_UP = 172, C_DOWN = 173, C_LEFT = 174, C_RIGHT = 175, C_ACCEPT = 176, C_BACK = 177;


        // { dict, clip, nhãn }.  Dict của gói Superman = tên file .ycd bỏ đuôi; clip = bỏ "export@".
        // Single fixed pose: arms pointing ahead.
        static readonly string[] Anim = {
            "export@nib@super@basicflight_fast_armspointingahead",
            "nib@super@basicflight_fast_armspointingahead",
            "arms pointing ahead"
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
        const Hash N_SetEntityHasGravity = (Hash)0x4A4722448F18EEF5;
        const Hash N_SetEntityVelocity = (Hash)0x1C99BB7B6E96D16F;
        const Hash N_SetEntityInvincible = (Hash)0x3882114BDE571AD4;
        const Hash N_BlockNonTempEvents = (Hash)0x9F8AA94D6D97DBF4;
        const Hash N_SetPedCanRagdoll = (Hash)0xB128377056A54E2A;
        const Hash N_IsControlPressed = (Hash)0xF3A21BCD95725A4A;
        const Hash N_IsControlJustPressed = (Hash)0x580417101DDB492F;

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

        bool lieOn, speedOn = true, grip, toggleWas, speedWas, menuWas, menuOpen;
        int menuRow;
        float offsetX = 0.00f, offsetY = 0.00f, offsetZ = 0.65f;
        float leftArm = 0f, rightArm = 0f, elbowBend = 0f, wristAngle = 0f;
        float gripX = 0f, gripY = 0f;
        bool cloneGravity = false;
        int configuredVehicleModel = 0;
        string currentVehicleSection = "Default";
        MenuPool nativeMenuPool;
        UIMenu nativeMenu;
        readonly List<UIMenuListItem> nativeItems = new List<UIMenuListItem>();
        const string IniPath = @"scripts\\SupermanBike.ini";

        int clone, lieSince, noticeUntil, tries, nextPlayTry;
        string activeDict;     // dict đã nạp được (null = chưa)
        string notice = "";

        public SupermanBike()
        {
            Interval = 0;
            LoadConfig();
            BuildNativeMenu();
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


            bool menuKey = Game.IsKeyPressed(KeyMenu);
            if (menuKey && !menuWas && nativeMenu != null)
            {
                nativeMenu.Visible = !nativeMenu.Visible;
                menuOpen = nativeMenu.Visible;
            }
            menuWas = menuKey;

            if (nativeMenuPool != null && nativeMenu != null)
            {
                try
                {
                    nativeMenuPool.ProcessMenus();
                    menuOpen = nativeMenu.Visible;
                }
                catch
                {
                    try { nativeMenu.Visible = false; } catch { }
                    nativeMenu = null; nativeMenuPool = null; nativeItems.Clear(); menuOpen = false;
                }
            }
            else
            {
                bool menuKey = Game.IsKeyPressed(KeyMenu);
                if (menuKey && !menuWas) menuOpen = !menuOpen;
                menuWas = menuKey;
                if (menuOpen) HandleTuneMenu();
            }

            bool sp = Game.IsKeyPressed(KeySpeed);
            if (sp && !speedWas) { speedOn = !speedOn; Notice(speedOn ? "Speed ON" : "Speed OFF"); }
            speedWas = sp;

            if (onBike && v.Model.Hash != configuredVehicleModel)
                LoadVehicleConfig(v);
            if (lieOn)
            {
                if (!onBike || ped.IsDead || v.IsDead) StopLie();
                else
                {
                    MaintainLie(ped);
                    RideBoost(ped, v);
                }
            }

            if (menuOpen && (nativeMenu == null || nativeMenuPool == null)) DrawTuneMenu();
            if (Game.GameTime < noticeUntil) Text(notice, 0.5f, 0.12f, 0.5f, true, true);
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
            Function.Call(N_SetEntityHasGravity, h, cloneGravity);
            Function.Call(N_SetEntityVisible, ped, false, false);
            lieOn = true; activeDict = null; lieSince = Game.GameTime;
            ApplyAttach(ped.CurrentVehicle);
            Notice("Lie ON: arms pointing ahead");
        }

        void ApplyAttach(Vehicle v)
        {
            if (!Exists(clone) || v == null || !v.Exists()) return;
            Function.Call(N_SetEntityHasGravity, clone, cloneGravity);
            // Fixed low, nearly horizontal placement; no manual offsets.
            // Lower clone close to tank and move slightly forward toward handlebars.
            Function.Call(N_AttachEntityToEntity, clone, v.Handle, 0, offsetX, offsetY, offsetZ, 0.0f, 0.0f, 0.0f, false, false, false, true, 2, true);
        }

        void LoadConfig()
        {
            // Load global defaults; each bike gets its own section after entering it.
            try
            {
                ScriptSettings cfg = ScriptSettings.Load(IniPath);
                offsetX = cfg.GetValue("Default", "X", 0.00f);
                offsetY = cfg.GetValue("Default", "Y", 0.00f);
                offsetZ = cfg.GetValue("Default", "Z", 0.65f);
                cloneGravity = cfg.GetValue("Default", "Gravity", false);
            }
            catch { }
        }

        string VehicleSection(Vehicle v)
        {
            return "Vehicle_" + v.Model.Hash.ToString("X8", CultureInfo.InvariantCulture);
        }

        void LoadVehicleConfig(Vehicle v)
        {
            if (v == null || !v.Exists()) return;
            configuredVehicleModel = v.Model.Hash;
            currentVehicleSection = VehicleSection(v);
            try
            {
                ScriptSettings cfg = ScriptSettings.Load(IniPath);
                offsetX = cfg.GetValue(currentVehicleSection, "X", 0.00f);
                offsetY = cfg.GetValue(currentVehicleSection, "Y", 0.00f);
                offsetZ = cfg.GetValue(currentVehicleSection, "Z", 0.65f);
                leftArm = cfg.GetValue(currentVehicleSection, "LeftArm", 0f);
                rightArm = cfg.GetValue(currentVehicleSection, "RightArm", 0f);
                elbowBend = cfg.GetValue(currentVehicleSection, "ElbowBend", 0f);
                wristAngle = cfg.GetValue(currentVehicleSection, "WristAngle", 0f);
                gripX = cfg.GetValue(currentVehicleSection, "GripX", 0f);
                gripY = cfg.GetValue(currentVehicleSection, "GripY", 0f);
                cloneGravity = cfg.GetValue(currentVehicleSection, "Gravity", false);
            }
            catch { }
            RefreshNativeLabels();
        }

        void SaveConfig()
        {
            try
            {
                ScriptSettings cfg = ScriptSettings.Load(IniPath);
                string section = currentVehicleSection;
                cfg.SetValue(section, "X", offsetX);
                cfg.SetValue(section, "Y", offsetY);
                cfg.SetValue(section, "Z", offsetZ);
                cfg.SetValue(section, "LeftArm", leftArm);
                cfg.SetValue(section, "RightArm", rightArm);
                cfg.SetValue(section, "ElbowBend", elbowBend);
                cfg.SetValue(section, "WristAngle", wristAngle);
                cfg.SetValue(section, "GripX", gripX);
                cfg.SetValue(section, "GripY", gripY);
                cfg.SetValue(section, "Gravity", cloneGravity);
                cfg.Save();
                Notice("Đã lưu cấu hình riêng: " + section);
            }
            catch { Notice("Không lưu được SupermanBike.ini"); }
        }

        void BuildNativeMenu()
        {
            try
            {
                nativeMenuPool = new MenuPool();
                nativeMenu = new UIMenu("SUPERMAN BIKE", "Dyza16");
                nativeMenuPool.Add(nativeMenu);
                nativeMenuPool.UseCursor = false;
                nativeMenuPool.ControlDisablingEnabled = true;
                nativeItems.Clear();
                string[] opts = { "−", "•", "+" };
                for (int i = 0; i < 11; i++)
                {
                    var item = new UIMenuListItem(NativeLabel(i), new List<dynamic>(opts), 1);
                    nativeMenu.AddItem(item);
                    nativeItems.Add(item);
                }
                nativeMenu.OnListChange += (sender, item, newIndex) =>
                {
                    int index = nativeItems.IndexOf(item);
                    if (index < 0) return;
                    float delta = newIndex == 0 ? -0.01f : (newIndex == 2 ? 0.01f : 0f);
                    if (delta != 0f) AdjustNativeValue(index, delta);
                    item.Index = 1;
                    if (lieOn) ApplyAttach(Game.Player.Character.CurrentVehicle);
                    RefreshNativeLabels();
                };
                nativeMenu.OnItemSelect += (sender, item, index) =>
                {
                    if (index == 10) SaveConfig();
                    RefreshNativeLabels();
                };
                nativeMenu.OnMenuClose += sender => { menuOpen = false; };
                nativeMenu.RefreshIndex();
            }
            catch
            {
                nativeMenu = null; nativeMenuPool = null; nativeItems.Clear();
            }
        }

        void AdjustNativeValue(int index, float d)
        {
            switch (index)
            {
                case 0: offsetX = ClampOffset(offsetX + d); break;
                case 1: offsetY = ClampOffset(offsetY + d); break;
                case 2: offsetZ = ClampOffset(offsetZ + d); break;
                case 3: leftArm = ClampOffset(leftArm + d); break;
                case 4: rightArm = ClampOffset(rightArm + d); break;
                case 5: elbowBend = ClampOffset(elbowBend + d); break;
                case 6: wristAngle = ClampOffset(wristAngle + d); break;
                case 7: gripX = ClampOffset(gripX + d); break;
                case 8: gripY = ClampOffset(gripY + d); break;
                case 9: cloneGravity = !cloneGravity; if (Exists(clone)) Function.Call(N_SetEntityHasGravity, clone, cloneGravity); break;
            }
        }

        string NativeLabel(int i)
        {
            switch (i)
            {
                case 0: return "Vị trí X: " + offsetX.ToString("0.00", CultureInfo.InvariantCulture);
                case 1: return "Vị trí trước/sau Y: " + offsetY.ToString("0.00", CultureInfo.InvariantCulture);
                case 2: return "Độ cao Z: " + offsetZ.ToString("0.00", CultureInfo.InvariantCulture);
                case 3: return "Left Arm - Tay trái: " + leftArm.ToString("0.00", CultureInfo.InvariantCulture);
                case 4: return "Right Arm - Tay phải: " + rightArm.ToString("0.00", CultureInfo.InvariantCulture);
                case 5: return "Elbow Bend - Độ gập khuỷu: " + elbowBend.ToString("0.00", CultureInfo.InvariantCulture);
                case 6: return "Wrist Angle - Góc cổ tay: " + wristAngle.ToString("0.00", CultureInfo.InvariantCulture);
                case 7: return "Grip Position X - Tay trên ghi-đông trái/phải: " + gripX.ToString("0.00", CultureInfo.InvariantCulture);
                case 8: return "Grip Position Y - Tay trên ghi-đông trước/sau: " + gripY.ToString("0.00", CultureInfo.InvariantCulture);
                case 9: return "Trọng lực: " + (cloneGravity ? "BẬT" : "TẮT");
                default: return "LƯU CẤU HÌNH XE NÀY";
            }
        }

        void RefreshNativeLabels()
        {
            for (int i = 0; i < nativeItems.Count; i++)
                nativeItems[i].Text = NativeLabel(i);
        }

        // F7 opens the live offset tuner. D-pad: choose axis / adjust; A saves; B closes.
        void HandleTuneMenu()
        {
            if (Function.Call<bool>(N_IsControlJustPressed, 0, C_BACK)) { menuOpen = false; return; }
            if (Function.Call<bool>(N_IsControlJustPressed, 0, C_UP)) menuRow = (menuRow + 2) % 3;
            if (Function.Call<bool>(N_IsControlJustPressed, 0, C_DOWN)) menuRow = (menuRow + 1) % 3;
            float step = Held(C_ACCEPT) ? 0.05f : 0.01f;
            bool changed = false;
            if (Function.Call<bool>(N_IsControlJustPressed, 0, C_LEFT)) { AdjustOffset(-step); changed = true; }
            if (Function.Call<bool>(N_IsControlJustPressed, 0, C_RIGHT)) { AdjustOffset(step); changed = true; }
            if (changed && lieOn)
            {
                Vehicle v = Game.Player.Character.CurrentVehicle;
                ApplyAttach(v);
            }
        }

        void AdjustOffset(float delta)
        {
            if (menuRow == 0) offsetX = ClampOffset(offsetX + delta);
            else if (menuRow == 1) offsetY = ClampOffset(offsetY + delta);
            else offsetZ = ClampOffset(offsetZ + delta);
        }

        float ClampOffset(float value) { return Math.Max(-1.5f, Math.Min(1.5f, value)); }

        void DrawTuneMenu()
        {
            Text("SUPERMAN BIKE - POSITION TUNER", 0.5f, 0.25f, 0.42f, true, true);
            string[] labels = { "X (trai/phai)", "Y (truoc/sau)", "Z (cao/thap)" };
            float[] values = { offsetX, offsetY, offsetZ };
            for (int i = 0; i < 3; i++)
            {
                string line = (menuRow == i ? "> " : "  ") + labels[i] + ": " + values[i].ToString("0.00", CultureInfo.InvariantCulture);
                Text(line, 0.5f, 0.30f + i * 0.035f, 0.34f, true, menuRow == i);
            }
            Text("DPAD: chon/chinh | A: buoc lon | B: dong | F7: dong", 0.5f, 0.42f, 0.28f, true, false);
        }


        static string[] Clips(string[] a)
        {
            if (!a[0].StartsWith("export@", StringComparison.OrdinalIgnoreCase)) return new[] { a[1] };
            string bare = a[1].StartsWith("nib@super@") ? a[1].Substring(10) : a[1];
            return new[] { a[1], "export@" + a[1], bare };
        }

        void FallbackToGame(string why)
        {
            ReleaseAnim();
            tries = 0;
            lieSince = Game.GameTime;
            Notice(why);
        }

        void ReleaseAnim()
        {
            if (activeDict != null)
            {
                if (Exists(clone)) foreach (string c in Clips(Anim)) Function.Call(N_StopAnimTask, clone, activeDict, c, 2.0f);
                Function.Call(N_RemoveAnimDict, activeDict);
                activeDict = null;
            }
        }

        void MaintainLie(Ped ped)
        {
            if (!Exists(clone)) { StopLie(); return; }
            Function.Call(N_SetEntityVisible, ped, false, false);
            // Keep the attached clone from accumulating gravity/velocity jitter.
            // Gravity is disabled once when the clone is created. Do not zero velocity every tick:
            // the attached ped should inherit the motorcycle's movement smoothly.

            string[] a = Anim;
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
                        FallbackToGame("DLC khong nap duoc (" + a[2] + ")");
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
                Notice("Clip not playing: " + a[2]);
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
