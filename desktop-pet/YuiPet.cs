using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace YuiDesktopPet
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool first;
            using (var instance = new Mutex(true, @"Local\WeiMusice.YuiAnimeWalker", out first))
            {
                if (!first) return;
                new Application().Run(new PetWindow());
            }
        }
    }

    // Window travel and monitor limits use the same Win32 screen coordinates, including
    // on monitors with negative origins. WPF handles scale changes inside the window.
    internal static class Desktop
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Bounds
        {
            public int Left, Top, Right, Bottom;
            public int Width { get { return Right - Left; } }
            public int Height { get { return Bottom - Top; } }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public Bounds Monitor, Work;
            public uint Flags;
        }

        [DllImport("user32.dll")]
        internal static extern bool GetWindowRect(IntPtr window, out Bounds rect);

        [DllImport("user32.dll")]
        internal static extern uint GetDoubleClickTime();

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr order,
            int x, int y, int width, int height, uint flags);

        internal static bool GetWorkArea(IntPtr window, out Bounds work)
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            bool ok = GetMonitorInfo(MonitorFromWindow(window, 2), ref info);
            work = info.Work;
            return ok;
        }

        internal static bool Move(IntPtr window, int x, int y)
        {
            const uint keepSizeOrderAndFocus = 0x0001 | 0x0004 | 0x0010;
            return SetWindowPos(window, IntPtr.Zero, x, y, 0, 0, keepSizeOrderAndFocus);
        }

        internal static int Clamp(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(value, max));
        }
    }

    internal sealed class PetWindow : Window
    {
        private enum Activity { Rest, Walk, Run, Turn, Greet, Shy, React, Guitar, LookBack, Shopping, Onion, TenderLook, Tearful, Door }
        // She hears the call over her shoulder while facing screen-left.
        private const int LookBackSide = 0;
        private static readonly double[] ShyHolds = { 0.15, 0.32, 0.49, 0.28 };
        private static readonly double[] ReactHolds = { 0.12, 0.17, 0.53, 0.36 };
        // Reach, tuck the chin, recoil, raise the hand, rub, then recover.
        private static readonly double[] ReactCelHolds = {
            0.070, 0.065, 0.100, 0.055, 0.060, 0.055, 0.105, 0.060,
            0.065, 0.070, 0.085, 0.085, 0.145, 0.110, 0.095, 0.085, 0.155
        };
        private static readonly double[] GuitarHolds = { 0.30, 0.12, 0.27, 0.11, 0.38, 0.38 };
        private static readonly double[] LegacyLookBackHolds = { 0.17, 0.28, 0.17, 0.50 };
        private static readonly double[] LegacyTurnHolds = { 0.085, 0.10, 0.10, 0.085 };
        private const double CycleSeconds = 0.72;
        private const double OutfitFade = 0.115;
        // The grounded shoe travels ~86 pixels per half-stride on the 256px canvas.
        private const double StrideToHeight = 0.67;

        private readonly BitmapSource idle;
        private readonly BitmapSource greet;
        private readonly BitmapSource blink;
        private readonly BitmapSource[] greetSequence;
        private readonly BitmapSource[] blinkSequence;
        private readonly BitmapSource[] right;
        private readonly BitmapSource[] left;
        private readonly BitmapSource[] rightWeight, leftWeight;
        private readonly BitmapSource[] runRight, runLeft;
        private readonly BitmapSource[] turns;
        private readonly BitmapSource[] shy;
        private readonly BitmapSource[] react;
        private readonly BitmapSource[] guitar;
        private readonly BitmapSource[] lookBack;
        private readonly BitmapSource[] shopping;
        private readonly double[] shoppingHolds;
        private readonly BitmapSource[] onion, tenderLook;
        private readonly double[] onionHolds, tenderLookHolds;
        private readonly BitmapSource[] tearful, door;
        private readonly double[] doorHolds;
        private static readonly double[] TearfulHolds = {
            0.10, 0.18, 0.12, 0.36, 0.13, 0.25, 0.105, 0.31,
            0.115, 0.10, 0.19, 0.16, 0.23, 0.15, 0.13, 0.14
        };
        private readonly double[] lookBackHolds;
        private readonly double[] shyHolds, reactHolds, guitarHolds, greetHolds;
        private BitmapSource[] gestureFrames;
        private double[] gestureHolds;
        private readonly Image character;
        private readonly HairMotion hairMotion = new HairMotion();
        private BitmapSource currentPose;
        private readonly ScaleTransform breath = new ScaleTransform(1, 1);
        private readonly RotateTransform nod = new RotateTransform();
        private readonly MenuItem sizeMenu = new MenuItem { Header = "桌宠大小" };
        private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Render);
        private readonly DispatcherTimer singleClick = new DispatcherTimer();
        private readonly Stopwatch clock = new Stopwatch();
        private readonly Random random = new Random();
        private IntPtr handle;
        private int petHeight = 176;
        private int anchorX;
        private int direction = -1;
        private double startX, stridePixels, walkLength, traveled, speed;
        private double landingTime;
        private int landingPhase;
        private double canvasScale, entryPixels, travelCycle, runPickup;
        private int halfSteps;
        private Action afterTravel;
        private double seconds, wait, blinkDelay, blinkRemaining, blinkLength;
        private double hairTime, hairOffset, hairVelocity;
        private double shyDelay, guitarDelay, turnEndHold;
        private int facing, turnTarget, pressCount;
        private int stopsUntilLookBack = 3;
        private Action afterTurn;
        private bool paused, dragged, stroll = true;
        private Point? press;
        private Activity activity;

        // A turn strip spans left profile to right profile with the resting
        // right-three-quarter angle two thirds of the way across.
        private int RightFacing { get { return turns == null ? 3 : turns.Length - 1; } }
        private int IdleFacing { get { return (int)Math.Round(RightFacing * 2.0 / 3); } }

        public PetWindow()
        {
            Title = "小唯漫步";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;

            idle = ReadImage("idle.png", true);
            greet = ReadImage("greet.png", false) ?? idle;
            RequireSize(greet, idle.PixelWidth, idle.PixelHeight);
            blink = ReadImage("blink.png", false);
            if (blink != null) RequireSize(blink, idle.PixelWidth, idle.PixelHeight);
            var wave = ReadStrip("greet-sequence.png", 3, false);
            if (wave != null && wave.Length == 9)
            {
                // Reuse the wrist arc for a second wave before the arm drops.
                int[] order = { 0, 1, 2, 3, 4, 5, 4, 3, 4, 5, 6, 7, 8 };
                greetSequence = Array.ConvertAll(order, delegate(int i) { return wave[i]; });
                greetHolds = new[] { 0.065, 0.070, 0.070, 0.095, 0.050, 0.105, 0.050,
                    0.095, 0.050, 0.110, 0.075, 0.075, 0.070 };
            }
            else if (wave != null)
            {
                greetSequence = wave;
                greetHolds = new double[wave.Length];
                for (int i = 0; i < greetHolds.Length; i++) greetHolds[i] = 0.075;
            }
            blinkSequence = ReadStrip("blink-sequence.png", 3, false);
            blinkDelay = NextBlinkDelay();
            right = ReadStrip("walk-right.png", 8, true);
            left = ReadStrip("walk-left.png", 8, true);
            rightWeight = ReadWalkWeight("walk-weight-right.png", right.Length);
            leftWeight = ReadWalkWeight("walk-weight-left.png", left.Length);
            runRight = ReadStrip("run-right.png", 24, false);
            runLeft = ReadStrip("run-left.png", 24, false);
            if ((runRight != null && runRight.Length != 24) || (runLeft != null && runLeft.Length != 24))
                throw new InvalidDataException("每向跑步图须包含完整 24 帧。");
            turns = ReadStrip("turn.png", 4, false);
            facing = IdleFacing;
            int[] straight = { 0, 1, 2, 3 };
            PrepareGesture(ReadStrip("shy.png", 4, false), straight, ShyHolds, null,
                ReadStrip("shy-out.png", 2, false), out shy, out shyHolds);
            PrepareGesture(ReadStrip("react.png", 4, false), straight, ReactHolds,
                ReadStrip("react-lead.png", 2, false), ReadStrip("react-out.png", 2, false),
                out react, out reactHolds, ReactCelHolds);
            // One pickup, two strokes with a short recoil between them, then let her hands settle.
            int[] twoStrokes = { 0, 1, 2, 1, 2, 3 };
            PrepareGesture(ReadStrip("guitar.png", 4, false), twoStrokes, GuitarHolds,
                ReadStrip("guitar-in.png", 2, false), ReadStrip("guitar-out.png", 2, false), out guitar, out guitarHolds);
            lookBack = ReadStrip("lookback.png", 4, false);
            if (lookBack != null) lookBackHolds = TimeLookBack(lookBack.Length);
            var bagPoses = ReadStrip("shopping.png", 6, false);
            var bagBeats = bagPoses != null && bagPoses.Length == 6
                ? new[] { 0.18, 0.18, 0.22, 0.78, 0.14, 0.28 }
                : new[] { 0.15, 0.18, 0.22, 0.88, 0.065, 0.72, 0.12, 0.32 };
            PrepareOutfitGesture(bagPoses, bagBeats, out shopping, out shoppingHolds);
            PrepareOutfitGesture(ReadStrip("onion.png", 6, false),
                new[] { 0.30, 0.15, 0.48, 0.095, 0.28, 0.15, 0.090, 0.36 }, out onion, out onionHolds);
            var tenderPoses = ReadStrip("tender-look.png", 6, false);
            var tenderBeats = tenderPoses != null && tenderPoses.Length == 12
                ? new[] { 0.16, 0.11, 0.32, 0.12, 0.10, 0.11, 0.10, 0.36, 0.10, 0.17, 0.50, 0.24 }
                : new[] { 0.40, 0.18, 0.12, 0.11, 0.39, 0.10, 0.17, 0.53, 0.25 };
            PrepareOutfitGesture(tenderPoses, tenderBeats, out tenderLook, out tenderLookHolds);
            tearful = ReadStrip("tearful.png", TearfulHolds.Length, false);
            if (tearful != null && tearful.Length != TearfulHolds.Length)
                throw new InvalidDataException("tearful.png requires one drawing per expression beat.");
            PrepareOutfitGesture(ReadStrip("door.png", 14, false),
                new[] { 0.14, 0.09, 0.08, 0.07, 0.14, 0.07, 0.075, 0.075, 0.09, 0.08, 0.11, 0.12, 0.10, 0.29 },
                out door, out doorHolds);
            shyDelay = 5 + random.NextDouble() * 4;
            guitarDelay = 14 + random.NextDouble() * 8;
            singleClick.Interval = TimeSpan.FromMilliseconds(Desktop.GetDoubleClickTime());
            singleClick.Tick += delegate { singleClick.Stop(); PlayGesture(Activity.Greet); };
            var transforms = new TransformGroup();
            transforms.Children.Add(breath);
            transforms.Children.Add(nod);
            character = new Image
            {
                Source = idle, Stretch = Stretch.Fill, Margin = new Thickness(6),
                Cursor = Cursors.Hand, RenderTransform = transforms,
                RenderTransformOrigin = new Point(0.5, 0.94)
            };
            currentPose = idle;
            RenderOptions.SetBitmapScalingMode(character, BitmapScalingMode.HighQuality);
            character.ContextMenu = MakeMenu();
            character.MouseLeftButtonDown += OnPress;
            character.MouseMove += OnMove;
            character.MouseLeftButtonUp += OnRelease;
            character.LostMouseCapture += delegate { press = null; };
            Content = character;
            SetSize(petHeight);

            var primary = SystemParameters.WorkArea;
            Left = Math.Max(primary.Left, primary.Right - Width - 22);
            Top = Math.Max(primary.Top, primary.Bottom - Height - 8);
            timer.Tick += OnTick;
            Loaded += delegate
            {
                handle = new WindowInteropHelper(this).Handle;
                Reanchor();
                Rest(0.65);
                clock.Start();
                timer.Start();
            };
            Closed += delegate { timer.Stop(); singleClick.Stop(); };
        }

        private static BitmapSource ReadImage(string name, bool required)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (stream == null)
                {
                    if (required) throw new InvalidDataException("缺少角色素材 " + name);
                    return null;
                }
                var png = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                png.Frames[0].Freeze();
                return png.Frames[0];
            }
        }

        private BitmapSource[] ReadWalkWeight(string name, int gaitCount)
        {
            var sheet = ReadStrip(name, gaitCount == 24 ? 6 : 11, false);
            if (gaitCount == 24 && sheet != null && sheet.Length != 6 && sheet.Length != 9)
                throw new InvalidDataException(name + " 的 24 帧步态须配 6 或 9 帧起停姿势。");
            return sheet;
        }

        private static void RequireSize(BitmapSource image, int width, int height)
        {
            if (image.PixelWidth != width || image.PixelHeight != height)
                throw new InvalidDataException("各动作的每帧画布须与待机图等大。");
        }

        private BitmapSource[] ReadStrip(string name, int minimumCount, bool required)
        {
            var strip = ReadImage(name, required);
            if (strip == null) return null;
            int w = idle.PixelWidth, h = idle.PixelHeight;
            int count = strip.PixelWidth / w;
            if (count < minimumCount)
                throw new InvalidDataException(name + " 的动作帧数不正确。");
            RequireSize(strip, checked(w * count), h);
            var frames = new BitmapSource[count];
            for (int i = 0; i < frames.Length; i++)
            {
                var frame = new CroppedBitmap(strip, new Int32Rect(i * w, 0, w, h));
                frame.Freeze();
                frames[i] = frame;
            }
            return frames;
        }

        private void PrepareOutfitGesture(BitmapSource[] poses, double[] beats,
            out BitmapSource[] sequence, out double[] holds)
        {
            sequence = null;
            holds = null;
            if (poses == null) return;
            sequence = new BitmapSource[poses.Length + 2];
            sequence[0] = sequence[sequence.Length - 1] = idle;
            Array.Copy(poses, 0, sequence, 1, poses.Length);
            holds = new double[sequence.Length];
            for (int i = 0; i < poses.Length; i++)
                holds[i + 1] = beats[(int)Math.Round(i * (beats.Length - 1.0) / (poses.Length - 1))];
            holds[0] = holds[holds.Length - 1] = OutfitFade;
            holds[1] += OutfitFade;
            holds[poses.Length] += OutfitFade;
        }

        // Four drawn accents are equally spaced on these sheets. Expose every
        // in-between in order, even on the returning strum between two strokes.
        private static void PrepareGesture(BitmapSource[] sheet, int[] accents, double[] accentHolds,
            BitmapSource[] lead, BitmapSource[] release,
            out BitmapSource[] sequence, out double[] holds, double[] celHolds = null)
        {
            sequence = null;
            holds = null;
            if (sheet == null) return;
            var frames = new List<BitmapSource>();
            var times = new List<double>();
            if (lead != null)
            {
                frames.AddRange(lead);
                for (int i = 0; i < lead.Length; i++) times.Add(0.070);
            }
            if (celHolds != null && sheet.Length == celHolds.Length)
            {
                frames.AddRange(sheet);
                times.AddRange(celHolds);
            }
            else
            {
                for (int i = 0; i < accents.Length; i++)
                {
                    int start = (int)Math.Round((sheet.Length - 1) * accents[i] / 3.0);
                    int end = i + 1 == accents.Length ? start
                        : (int)Math.Round((sheet.Length - 1) * accents[i + 1] / 3.0);
                    int steps = Math.Abs(end - start);
                    double exposure = Math.Min(0.065, accentHolds[i] / Math.Max(1, steps));
                    frames.Add(sheet[start]);
                    times.Add(accentHolds[i] - Math.Max(0, steps - 1) * exposure);
                    for (int j = 1; j < steps; j++)
                    {
                        frames.Add(sheet[start + j * Math.Sign(end - start)]);
                        times.Add(exposure);
                    }
                }
            }
            if (release != null)
            {
                frames.AddRange(release);
                for (int i = 0; i < release.Length; i++) times.Add(0.080);
            }
            sequence = frames.ToArray();
            holds = times.ToArray();
        }

        private ContextMenu MakeMenu()
        {
            var menu = new ContextMenu();
            var actions = new MenuItem { Header = "和小唯互动" };
            AddAction(actions, "挥手打招呼（单击）", delegate { PlayGesture(Activity.Greet); });
            if (runRight != null && runLeft != null)
                AddAction(actions, "背琴包跑一段", delegate { StartTravel(true); });
            if (shy != null) AddAction(actions, "害羞地躲一下", delegate { PlayGesture(Activity.Shy); });
            if (react != null) AddAction(actions, "吓一跳，揉揉额头（双击）", delegate { PlayGesture(Activity.React); });
            if (turns != null) AddAction(actions, "转身看看", delegate
            {
                int side = facing < IdleFacing ? 0 : RightFacing;
                TurnTo(side, delegate
                {
                    TurnTo(RightFacing - side, delegate { TurnTo(IdleFacing, delegate { Rest(1.1); }); }, 0.27);
                });
            });
            if (guitar != null) AddAction(actions, "弹一下吉太", delegate { PlayGesture(Activity.Guitar); });
            if (lookBack != null) AddAction(actions, "叫小唯回头", delegate { PlayGesture(Activity.LookBack); });
            if (shopping != null) AddAction(actions, "拎着袋子发会儿呆", delegate { PlayGesture(Activity.Shopping); });
            if (onion != null) AddAction(actions, "被洋葱辣出眼泪", delegate { PlayGesture(Activity.Onion); });
            if (tearful != null) AddAction(actions, "忍住眼泪，还是哭出来", delegate { PlayGesture(Activity.Tearful); });
            if (door != null) AddAction(actions, "拉开门，回头比个 V", delegate { PlayGesture(Activity.Door); });
            if (tenderLook != null) AddAction(actions, "低头，再抬眼看你", delegate { PlayGesture(Activity.TenderLook); });
            menu.Items.Add(actions);
            var walking = new MenuItem { Header = "在桌面散步", IsCheckable = true, IsChecked = true };
            walking.Click += delegate
            {
                stroll = walking.IsChecked;
                if (paused && !UsesContactGait()) Rest(0.35);
                else TurnTo(IdleFacing, delegate { Rest(0.35); });
            };
            var pause = new MenuItem { Header = "暂停动作", IsCheckable = true };
            pause.Click += delegate
            {
                paused = pause.IsChecked;
                actions.IsEnabled = !paused;
                singleClick.Stop();
                clock.Restart();
                if (paused) timer.Stop(); else timer.Start();
            };
            AddSize("小", 132);
            AddSize("中", 176);
            AddSize("大", 240);
            menu.Items.Add(walking);
            menu.Items.Add(pause);
            menu.Items.Add(sizeMenu);
            menu.Items.Add(new Separator());
            var quit = new MenuItem { Header = "退出小唯" };
            quit.Click += delegate { Close(); };
            menu.Items.Add(quit);
            menu.Opened += delegate { singleClick.Stop(); };
            menu.Closed += delegate { clock.Restart(); };
            return menu;
        }

        private static void AddAction(MenuItem menu, string label, Action action)
        {
            var item = new MenuItem { Header = label };
            item.Click += delegate { action(); };
            menu.Items.Add(item);
        }

        private void AddSize(string label, int height)
        {
            var item = new MenuItem { Header = label, Tag = height, IsCheckable = true };
            item.Click += delegate { SetSize(height); };
            sizeMenu.Items.Add(item);
        }

        private void SetSize(int height)
        {
            Desktop.Bounds old, current, work;
            bool shown = Desktop.GetWindowRect(handle, out old) && handle != IntPtr.Zero;
            petHeight = height;
            Width = Math.Ceiling((double)height * idle.PixelWidth / idle.PixelHeight) + character.Margin.Left + character.Margin.Right;
            Height = height + character.Margin.Top + character.Margin.Bottom;
            foreach (MenuItem item in sizeMenu.Items) item.IsChecked = (int)item.Tag == height;
            if (!shown || !Desktop.GetWindowRect(handle, out current) || !Desktop.GetWorkArea(handle, out work)) return;
            int x = Desktop.Clamp(old.Left + (old.Width - current.Width) / 2, work.Left, work.Right - current.Width);
            int y = Desktop.Clamp(old.Bottom - current.Height, work.Top, work.Bottom - current.Height);
            Desktop.Move(handle, x, y);
            Reanchor();
            Rest(0.5);
        }

        private void Reanchor()
        {
            Desktop.Bounds rect, work;
            if (!Desktop.GetWindowRect(handle, out rect) || !Desktop.GetWorkArea(handle, out work)) return;
            int x = Desktop.Clamp(rect.Left, work.Left, work.Right - rect.Width);
            int y = Desktop.Clamp(rect.Top, work.Top, work.Bottom - rect.Height);
            if (x != rect.Left || y != rect.Top) Desktop.Move(handle, x, y);
            anchorX = x;
        }

        private void Rest(double duration)
        {
            activity = Activity.Rest;
            afterTravel = null;
            character.Opacity = 1;
            afterTurn = null;
            facing = IdleFacing;
            seconds = 0;
            wait = duration;
            blinkRemaining = 0;
            ShowPose(idle);
            breath.ScaleY = 1;
            nod.Angle = 0;
            timer.Interval = TimeSpan.FromMilliseconds(33);
        }

        private void ShowPose(BitmapSource pose)
        {
            // Always deform the original cel, never an already displaced bitmap.
            currentPose = pose;
            character.Source = hairMotion.Apply(pose, hairOffset);
        }

        private void AdvanceHair(double dt)
        {
            hairTime += dt;
            double target = 0.32 * Math.Sin(hairTime * 2.30) + 0.09 * Math.Sin(hairTime * 3.70);
            switch (activity)
            {
                case Activity.Walk:
                case Activity.Run:
                    double pace = Math.Min(1, speed * travelCycle / stridePixels);
                    double bob = Math.Sin(4 * Math.PI * traveled / stridePixels);
                    target += pace * direction * (0.70 * bob - 0.42);
                    break;
                case Activity.Turn:
                    target -= 0.80 * Math.Sign(turnTarget - facing);
                    break;
                case Activity.LookBack:
                    target -= 0.86 * Math.Sin(Math.Min(2 * Math.PI, seconds * 6.8));
                    break;
                case Activity.Guitar:
                    target += 0.72 * Math.Sin(seconds * 15);
                    break;
                case Activity.React:
                    target += 0.73 * Math.Sin(Math.Min(2 * Math.PI, seconds * 8.3));
                    break;
                case Activity.Shy:
                case Activity.Greet:
                    target += 0.42 * Math.Sin(Math.Min(2 * Math.PI, seconds * 6.5));
                    break;
                case Activity.TenderLook:
                case Activity.Tearful:
                    target += 0.38 * Math.Sin(Math.Min(2 * Math.PI, Math.Max(0, seconds - 0.62) * 7));
                    break;
            }
            // Exact critically damped spring; on a stop the tips keep their velocity
            // and settle without depending on how frequently WPF delivers its ticks.
            const double frequency = 14;
            double offset = hairOffset - target;
            double slope = hairVelocity + frequency * offset;
            double decay = Math.Exp(-frequency * dt);
            hairOffset = target + (offset + slope * dt) * decay;
            hairVelocity = (hairVelocity - frequency * slope * dt) * decay;
            ShowPose(currentPose);
        }

        private void OnTick(object sender, EventArgs e)
        {
            double delta = Math.Min(0.09, clock.Elapsed.TotalSeconds);
            clock.Restart();
            if (paused || dragged || press.HasValue || character.ContextMenu.IsOpen) return;
            seconds += delta;
            blinkDelay -= delta;
            shyDelay -= delta;
            guitarDelay -= delta;
            if (activity == Activity.Walk || activity == Activity.Run)
            {
                AdvanceWalk(delta);
            }
            else if (activity == Activity.Turn)
            {
                AdvanceTurn();
            }
            else if (activity == Activity.Greet && greetSequence == null)
            {
                nod.Angle = -3.4 * Math.Sin(Math.PI * Math.Min(1, seconds / 0.7));
                if (seconds >= 0.9) Rest(0.8);
            }
            else if (activity == Activity.Rest)
            {
                breath.ScaleY = 1 + 0.007 * Math.Sin(seconds * Math.PI / 1.55);
                bool settled = seconds >= 0.5 && (!stroll || wait - seconds >= 0.55);
                if (stroll && seconds >= wait) StartWalk();
                else if (settled && guitar != null && guitarDelay <= 0)
                    PlayGesture(Activity.Guitar);
                else if (settled && shy != null && shyDelay <= 0)
                    PlayGesture(Activity.Shy);
                else UpdateRestingEyes(delta);
            }
            else AdvanceGesture();
            AdvanceHair(delta);
        }

        private void TurnTo(int target, Action finished, double endHold = 0)
        {
            if (UsesContactGait())
            {
                StopAtContact(delegate { TurnTo(target, finished, endHold); });
                return;
            }
            afterTurn = null;
            character.Opacity = 1;
            blinkRemaining = 0;
            breath.ScaleY = 1;
            nod.Angle = 0;
            if (turns == null || facing == target)
            {
                facing = target;
                finished();
                return;
            }
            activity = Activity.Turn;
            turnTarget = target;
            turnEndHold = endHold;
            afterTurn = finished;
            seconds = 0;
            ShowPose(turns[facing]);
            timer.Interval = TimeSpan.FromMilliseconds(16);
        }

        private void AdvanceTurn()
        {
            double hold = turns.Length == 4 ? LegacyTurnHolds[facing] : Math.Max(1.0 / 24, 0.42 / turns.Length);
            if (facing == turnTarget) hold += turnEndHold;
            if (seconds < hold) return;
            if (facing == turnTarget)
            {
                Action finished = afterTurn;
                afterTurn = null;
                finished();
                return;
            }
            seconds -= hold;
            facing += Math.Sign(turnTarget - facing);
            ShowPose(turns[facing]);
        }

        private void PlayGesture(Activity gesture)
        {
            if (paused) return;
            singleClick.Stop();
            int entry = gesture == Activity.LookBack ? LookBackSide : IdleFacing;
            TurnTo(entry, delegate
            {
                activity = gesture;
                seconds = 0;
                switch (gesture)
                {
                    case Activity.Shy:
                        shyDelay = 10 + random.NextDouble() * 12;
                        gestureFrames = shy;
                        gestureHolds = shyHolds;
                        break;
                    case Activity.React:
                        gestureFrames = react;
                        gestureHolds = reactHolds;
                        break;
                    case Activity.Guitar:
                        guitarDelay = 30 + random.NextDouble() * 24;
                        shyDelay = Math.Max(shyDelay, 5);
                        gestureFrames = guitar;
                        gestureHolds = guitarHolds;
                        break;
                    case Activity.LookBack:
                        stopsUntilLookBack = random.Next(3, 6);
                        shyDelay = Math.Max(shyDelay, 5);
                        guitarDelay = Math.Max(guitarDelay, 5);
                        gestureFrames = lookBack;
                        gestureHolds = lookBackHolds;
                        break;
                    case Activity.Shopping:
                        gestureFrames = shopping;
                        gestureHolds = shoppingHolds;
                        break;
                    case Activity.Onion:
                        gestureFrames = onion;
                        gestureHolds = onionHolds;
                        break;
                    case Activity.TenderLook:
                        gestureFrames = tenderLook;
                        gestureHolds = tenderLookHolds;
                        break;
                    case Activity.Tearful:
                        gestureFrames = tearful;
                        gestureHolds = TearfulHolds;
                        break;
                    case Activity.Door:
                        gestureFrames = door;
                        gestureHolds = doorHolds;
                        break;
                    default:
                        gestureFrames = greetSequence;
                        gestureHolds = greetHolds;
                        break;
                }
                ShowPose(gestureFrames != null ? gestureFrames[0] : greet);
                timer.Interval = TimeSpan.FromMilliseconds(16);
                clock.Restart();
            });
        }

        private void AdvanceGesture()
        {
            double elapsed = seconds;
            for (int i = 0; i < gestureFrames.Length; i++)
            {
                if (elapsed < gestureHolds[i])
                {
                    if (activity == Activity.LookBack) facing = FacingDuringLookBack(i);
                    if (activity == Activity.Shopping || activity == Activity.Onion || activity == Activity.TenderLook || activity == Activity.Door)
                        character.Opacity = OutfitOpacity(i, elapsed);
                    ShowPose(gestureFrames[i]);
                    return;
                }
                elapsed -= gestureHolds[i];
            }
            Rest(activity == Activity.LookBack ? 1.4 + random.NextDouble() * 1.3 : 0.85);
        }

        private double OutfitOpacity(int frame, double elapsed)
        {
            // Change outfits at the transparent instant between the two drawings.
            int last = gestureFrames.Length - 1;
            double opacity = 1;
            if (frame == 0 || frame == last - 1) opacity = (gestureHolds[frame] - elapsed) / OutfitFade;
            else if (frame == 1 || frame == last) opacity = elapsed / OutfitFade;
            return Math.Max(0, Math.Min(1, opacity));
        }

        private static double[] TimeLookBack(int count)
        {
            if (count == 4) return LegacyLookBackHolds;
            // The new strip includes the arm release and a settled return to idle.
            // Brief holds preserve the eye contact and the invitation without
            // freezing the action at full extension.
            var holds = new double[count];
            for (int i = 0; i < count; i++) holds[i] = 0.060;
            // In the 20-cel cut, two pickup poses precede the four drawn accents.
            holds[count == 20 ? 2 : 0] += 0.035;
            holds[count == 20 ? 6 : (int)Math.Round((count - 1) * 0.25)] += 0.045;
            holds[count == 20 ? 10 : (int)Math.Round((count - 1) * 0.50)] += 0.025;
            holds[count == 20 ? 14 : (int)Math.Round((count - 1) * 0.75)] += 0.105;
            return holds;
        }

        private int FacingDuringLookBack(int frame)
        {
            double turnEnd = lookBack.Length == 4 ? 2 : (lookBack.Length - 1) * 0.50;
            return (int)Math.Round(IdleFacing * Math.Min(1, frame / turnEnd));
        }

        private double NextBlinkDelay()
        {
            return 2.6 + random.NextDouble() * 2.2;
        }

        private void OpenEyes()
        {
            blinkRemaining = 0;
            ShowPose(idle);
            timer.Interval = TimeSpan.FromMilliseconds(33);
        }

        private void UpdateRestingEyes(double delta)
        {
            if (blink == null && blinkSequence == null) return;
            if (blinkRemaining > 0)
            {
                blinkRemaining -= delta;
                if (blinkRemaining <= 0) OpenEyes();
                else if (blinkSequence != null)
                {
                    int frame = (int)((1 - blinkRemaining / blinkLength) * blinkSequence.Length);
                    ShowPose(blinkSequence[Math.Min(frame, blinkSequence.Length - 1)]);
                }
                return;
            }
            // A blink that becomes due mid-stride waits for the next natural pause.
            if (blinkDelay > 0 || seconds < 0.28 || (stroll && wait - seconds < 0.24)) return;
            blinkDelay = NextBlinkDelay();
            blinkLength = (blinkSequence == null ? 0.115 : 0.165) + random.NextDouble() * 0.025;
            blinkRemaining = blinkLength;
            ShowPose(blinkSequence == null ? blink : blinkSequence[0]);
            timer.Interval = TimeSpan.FromMilliseconds(16);
        }

        private void StartWalk()
        {
            StartTravel(false);
        }

        private void StartTravel(bool run)
        {
            if (paused) return;
            if (UsesContactGait())
            {
                StopAtContact(delegate { StartTravel(run); });
                return;
            }
            if (run || (left.Length == 24 && right.Length == 24))
            {
                StartContactTravel(run);
                return;
            }
            Desktop.Bounds rect, work;
            if (!Desktop.GetWindowRect(handle, out rect) || !Desktop.GetWorkArea(handle, out work))
            { Rest(1); return; }
            double bodyPixels = rect.Height * petHeight / Height;
            int radius = (int)(bodyPixels * 2.25);
            int minX = Math.Max(work.Left, anchorX - radius);
            int maxX = Math.Min(work.Right - rect.Width, anchorX + radius);
            if (rect.Left < minX || rect.Left > maxX)
            {
                Reanchor();
                Rest(0.4);
                return;
            }
            stridePixels = Math.Max(8, bodyPixels * StrideToHeight);
            travelCycle = CycleSeconds;
            double halfStride = stridePixels / 2;
            double available = direction > 0 ? maxX - rect.Left : rect.Left - minX;
            double opposite = direction > 0 ? rect.Left - minX : maxX - rect.Left;
            if (available < 1.5 * stridePixels && opposite > available)
            {
                direction = -direction;
                available = opposite;
            }
            int steps = Math.Min(random.Next(5, 10), (int)Math.Floor(available / halfStride));
            if (steps < 1) { Rest(1.5); return; }
            startX = rect.Left;
            walkLength = Math.Floor(steps * halfStride);
            traveled = 0;
            speed = 0;
            landingTime = 0;
            TurnTo(direction > 0 ? RightFacing : 0, delegate
            {
                activity = Activity.Walk;
                seconds = 0;
                BitmapSource[] gait = direction > 0 ? right : left;
                ShowPose(WalkPose(gait, gait.Length / 4, 0));
                timer.Interval = TimeSpan.FromMilliseconds(gait.Length > 8 ? 16 : 25);
            });
        }

        private bool UsesContactGait()
        {
            return activity == Activity.Run || (activity == Activity.Walk && left.Length == 24 && right.Length == 24);
        }

        private BitmapSource[] TravelGait(bool run)
        {
            if (run) return direction > 0 ? runRight : runLeft;
            return direction > 0 ? right : left;
        }

        private BitmapSource[] TravelWeights(bool run)
        {
            return run ? null : (direction > 0 ? rightWeight : leftWeight);
        }

        private double ClosingDistance(int steps, BitmapSource[] weights)
        {
            if (weights == null) return 0;
            // At contact the leading ankle is +25 on the 256px canvas.
            // In the standing drawing the near/far ankles are +2.5/-2.5.
            return ((steps & 1) == 0 ? 22.5 : 27.5) * canvasScale;
        }

        private void StartContactTravel(bool run)
        {
            Desktop.Bounds rect, work;
            if (!Desktop.GetWindowRect(handle, out rect) || !Desktop.GetWorkArea(handle, out work))
            { Rest(1); return; }
            var surface = PresentationSource.FromVisual(character);
            if (surface == null || surface.CompositionTarget == null || character.ActualWidth <= 0)
            { Rest(0.5); return; }
            // The PNG fills the Image's content box. Exclude the WPF margin
            // and use the monitor's physical horizontal DPI, including at 150%.
            double canvasPixels = character.ActualWidth * surface.CompositionTarget.TransformToDevice.M11;
            canvasScale = canvasPixels / 256.0;
            stridePixels = (run ? 128 : 100) * canvasScale;
            travelCycle = run ? 0.70 : 1.08;
            double radius = 2.25 * canvasPixels;
            double minX = run ? work.Left : Math.Max(work.Left, anchorX - radius);
            double maxX = run ? work.Right - rect.Width : Math.Min(work.Right - rect.Width, anchorX + radius);
            double room = direction > 0 ? maxX - rect.Left : rect.Left - minX;
            double opposite = direction > 0 ? rect.Left - minX : maxX - rect.Left;
            if (room < stridePixels * (run ? 3.0 : 1.5) && opposite > room)
            { direction = -direction; room = opposite; }
            BitmapSource[] weights = TravelWeights(run);
            entryPixels = weights == null ? 0 : 22.5 * canvasScale;
            halfSteps = random.Next(run ? 6 : 5, run ? 11 : 10);
            if (weights != null && weights.Length == 6) halfSteps &= ~1;
            int increment = weights != null && weights.Length == 6 ? 2 : 1;
            while (halfSteps > 0 && entryPixels + halfSteps * stridePixels / 2 + ClosingDistance(halfSteps, weights) > room)
                halfSteps -= increment;
            if (halfSteps < 1) { Rest(0.8); return; }
            walkLength = entryPixels + halfSteps * stridePixels / 2 + ClosingDistance(halfSteps, weights);
            traveled = 0;
            speed = 0;
            startX = rect.Left;
            afterTravel = null;
            landingTime = 0;
            runPickup = run ? OutfitFade : 0;
            TurnTo(direction > 0 ? RightFacing : 0, delegate
            {
                activity = run ? Activity.Run : Activity.Walk;
                seconds = 0;
                if (run) ShowPose(turns != null ? turns[facing] : idle);
                else ShowPose(weights == null ? TravelGait(false)[0] : weights[0]);
                // A running cel lasts 29 ms. Request a tick inside one Windows
                // timer quantum so two 16 ms quanta never set the cadence.
                timer.Interval = TimeSpan.FromMilliseconds(run ? 8 : 16);
                clock.Restart();
            });
        }

        private void StopAtContact(Action then)
        {
            afterTravel = then;
            if (landingTime > 0) return;
            bool run = activity == Activity.Run;
            BitmapSource[] weights = TravelWeights(run);
            double half = stridePixels / 2;
            double braking = speed * speed / (2 * (stridePixels / travelCycle / 0.23));
            int steps = Math.Max(0, (int)Math.Ceiling((traveled - entryPixels) / half));
            if (weights != null && weights.Length == 6 && (steps & 1) != 0) steps++;
            int increment = weights != null && weights.Length == 6 ? 2 : 1;
            while (steps < halfSteps && entryPixels + steps * half + ClosingDistance(steps, weights) < traveled + braking)
                steps += increment;
            halfSteps = Math.Min(halfSteps, steps);
            walkLength = entryPixels + halfSteps * half + ClosingDistance(halfSteps, weights);
        }

        private void FinishContactTravel()
        {
            bool run = activity == Activity.Run;
            activity = Activity.Rest;
            character.Opacity = 1;
            direction = -direction;
            var next = afterTravel;
            afterTravel = null;
            if (run) Reanchor();
            if (next != null) next();
            else if (!run && stroll && lookBack != null && --stopsUntilLookBack <= 0 && facing == LookBackSide)
                PlayGesture(Activity.LookBack);
            else TurnTo(IdleFacing, delegate { Rest(1.4 + random.NextDouble() * 2.5); });
        }

        // Drawing and physical window location change together. A supporting
        // ankle moves back one cell in the image exactly as the window advances.
        private void AdvanceContactTravel(double dt)
        {
            bool run = activity == Activity.Run;
            BitmapSource[] gait = TravelGait(run), weight = TravelWeights(run);
            if (runPickup > 0)
            {
                runPickup = Math.Max(0, runPickup - dt);
                character.Opacity = runPickup / OutfitFade;
                if (runPickup == 0) ShowPose(gait[0]);
                return;
            }
            if (landingTime > 0)
            {
                landingTime -= dt;
                if (landingTime <= 0) { FinishContactTravel(); return; }
                if (run)
                {
                    if (landingTime <= OutfitFade) ShowPose(turns != null ? turns[facing] : idle);
                    character.Opacity = Math.Min(1, Math.Abs(landingTime - OutfitFade) / OutfitFade);
                }
                return;
            }
            if (run) character.Opacity = Math.Min(1, character.Opacity + dt / OutfitFade);
            dt = Math.Min(dt, travelCycle / gait.Length);
            double cruise = stridePixels / travelCycle, acceleration = cruise / 0.23;
            double brake = Math.Sqrt(2 * acceleration * Math.Max(0, walkLength - traveled));
            speed = Math.Min(Math.Min(speed + acceleration * dt, cruise), brake);
            traveled = Math.Min(walkLength, traveled + speed * dt);
            double loopEnd = entryPixels + halfSteps * stridePixels / 2;
            double displayDistance;
            BitmapSource pose;
            if (traveled < entryPixels)
            {
                double portion = traveled / entryPixels;
                int k = TransitionCell(portion);
                displayDistance = entryPixels * TransitionProgress[k];
                pose = k == 3 ? gait[0] : weight[k];
            }
            else if (traveled <= loopEnd || weight == null)
            {
                int cell = Math.Min(halfSteps * 12, (int)Math.Round((traveled - entryPixels) * 24 / stridePixels));
                displayDistance = entryPixels + cell * stridePixels / 24;
                pose = gait[cell % 24];
            }
            else
            {
                double distance = ClosingDistance(halfSteps, weight);
                int k = TransitionCell((traveled - loopEnd) / distance);
                int contact = (halfSteps & 1) == 0 ? 0 : 12;
                displayDistance = loopEnd + distance * TransitionProgress[k];
                pose = k == 0 ? gait[contact] : weight[(contact == 0 ? 3 : 6) + k - 1];
            }
            Desktop.Bounds rect, work;
            if (!Desktop.GetWindowRect(handle, out rect) || !Desktop.GetWorkArea(handle, out work))
            { Rest(0.5); return; }
            int x = (int)Math.Round(startX + direction * displayDistance);
            if (x < work.Left || x + rect.Width > work.Right) { Reanchor(); Rest(0.5); return; }
            if (rect.Left != x && !Desktop.Move(handle, x, rect.Top)) { Rest(0.5); return; }
            ShowPose(pose);
            if (traveled >= walkLength) { speed = 0; landingTime = run ? 2 * OutfitFade : 0.085; }
        }

        private static readonly double[] TransitionProgress = { 0, 0.30, 0.65, 1 };

        private static int TransitionCell(double portion)
        {
            if (portion < 0.15) return 0;
            if (portion < 0.475) return 1;
            return portion < 0.825 ? 2 : 3;
        }

        private BitmapSource WalkPose(BitmapSource[] gait, int phase, double pace)
        {
            BitmapSource[] weight = direction > 0 ? rightWeight : leftWeight;
            if (gait.Length != 16 || weight == null) return gait[phase];
            if (traveled < stridePixels * 0.13 && pace < 0.98)
            {
                if (phase == 4) return weight[traveled < stridePixels * 0.020 ? 0 : 1];
                if (phase == 5) return weight[2];
            }
            // The near and far foot have different passing drawings on braking.
            if (walkLength - traveled < stridePixels * 0.14 && pace < 0.99)
            {
                if (phase >= 2 && phase <= 4) return weight[3 + phase - 2];
                if (phase >= 10 && phase <= 12) return weight[6 + phase - 10];
            }
            return gait[phase];
        }

        private void FinishWalk()
        {
            direction = -direction;
            if (lookBack != null && --stopsUntilLookBack <= 0 && facing == LookBackSide)
                PlayGesture(Activity.LookBack);
            else TurnTo(IdleFacing, delegate { Rest(1.4 + random.NextDouble() * 2.5); });
        }

        private void AdvanceWalk(double dt)
        {
            if (UsesContactGait()) { AdvanceContactTravel(dt); return; }
            BitmapSource[] gait = direction > 0 ? right : left;
            BitmapSource[] weight = direction > 0 ? rightWeight : leftWeight;
            if (landingTime > 0)
            {
                // The planted shoe now stays put. The head carries through the
                // stop, recovers through the ordinary passing drawing, then lifts.
                landingTime -= dt;
                if (landingTime <= 0) FinishWalk();
                else if (landingTime < 0.052) ShowPose(weight[landingPhase == 4 ? 9 : 10]);
                else if (landingTime < 0.095) ShowPose(gait[landingPhase]);
                return;
            }
            Desktop.Bounds rect, work;
            if (!Desktop.GetWindowRect(handle, out rect) || !Desktop.GetWorkArea(handle, out work))
            { Rest(1); return; }
            int destination = (int)(startX + direction * walkLength);
            if (destination < work.Left || destination + rect.Width > work.Right)
            {
                Reanchor();
                Rest(0.5);
                return;
            }

            // Ease into the first step and brake into the final passing pose. The gait
            // is driven by displacement, so slower steps near either end stay planted.
            double cruise = stridePixels / CycleSeconds;
            double acceleration = cruise / 0.16;
            double remaining = Math.Max(0, walkLength - traveled);
            double brakingSpeed = Math.Sqrt(2 * acceleration * remaining);
            speed = Math.Min(Math.Min(cruise, brakingSpeed), speed + acceleration * dt);
            traveled = Math.Min(walkLength, traveled + speed * dt);
            int x = (int)Math.Round(startX + direction * traveled);
            if (rect.Left != x && !Desktop.Move(handle, x, rect.Top)) { Rest(1); return; }
            // Use integer window pixels, including ticks on which the window did not move.
            double placed = Math.Abs(x - startX);
            int phase = (gait.Length / 4 + (int)Math.Floor(placed * gait.Length / stridePixels)) % gait.Length;
            ShowPose(WalkPose(gait, phase, speed / cruise));
            if (traveled >= walkLength)
            {
                if (gait.Length != 16 || weight == null) { FinishWalk(); return; }
                int halfSteps = (int)Math.Round(2 * walkLength / stridePixels);
                landingPhase = (halfSteps & 1) == 0 ? 4 : 12;
                landingTime = 0.145;
                speed = 0;
                ShowPose(weight[landingPhase == 4 ? 5 : 8]);
            }
        }

        private void OnPress(object sender, MouseButtonEventArgs e)
        {
            singleClick.Stop();
            pressCount = e.ClickCount;
            if (blinkRemaining > 0) OpenEyes();
            if (character.CaptureMouse()) press = character.PointToScreen(e.GetPosition(character));
            e.Handled = true;
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!press.HasValue || e.LeftButton != MouseButtonState.Pressed) return;
            var delta = character.PointToScreen(e.GetPosition(character)) - press.Value;
            var source = PresentationSource.FromVisual(this);
            if (source == null) return;
            var dip = source.CompositionTarget.TransformFromDevice.Transform(delta);
            if (Math.Abs(dip.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(dip.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            dragged = true;
            character.ReleaseMouseCapture();
            try
            {
                if (Mouse.LeftButton == MouseButtonState.Pressed) DragMove();
            }
            finally
            {
                dragged = false;
                Reanchor();
                Rest(0.9);
                clock.Restart();
            }
        }

        private void OnRelease(object sender, MouseButtonEventArgs e)
        {
            if (!press.HasValue) return;
            press = null;
            character.ReleaseMouseCapture();
            if (!paused && react != null && pressCount == 1)
            {
                // Hold still under the cursor until Windows' double-click interval expires.
                TurnTo(IdleFacing, delegate { Rest(singleClick.Interval.TotalSeconds + 0.25); });
                singleClick.Start();
            }
            else PlayGesture(react != null && pressCount == 2 ? Activity.React : Activity.Greet);
            e.Handled = true;
        }
    }
}
