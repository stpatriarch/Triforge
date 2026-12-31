using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Foundation;
using UIKit;
using Triforge.Host;
using Triforge.RomData;

namespace Triforge.iOS;

/// <summary>The game alone: the ROM is put in the app's folder (Files app), its data made at the first start.</summary>
[Register("AppDelegate")]
public sealed class AppDelegate : UIApplicationDelegate
{
    private static string s_folder;
    private TriforgeEngine _engine;
    private UIWindow _window;
    private UILabel _label;

    private static void Main(string[] args)
    {
        s_folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) + "/";
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", s_folder);
        Directory.SetCurrentDirectory(s_folder);
        UIApplication.Main(args, null, typeof(AppDelegate));
    }

    public override bool FinishedLaunching(UIApplication app, NSDictionary options)
    {
        var page = new UIViewController();
        _label = new UILabel(UIScreen.MainScreen.Bounds)
        {
            Lines = 0, TextAlignment = UITextAlignment.Center,
            TextColor = UIColor.White, BackgroundColor = UIColor.Black,
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
            Text = "Loading...",
        };
        page.View.AddSubview(_label);
        _window = new UIWindow(UIScreen.MainScreen.Bounds) { RootViewController = page };
        _window.MakeKeyAndVisible();

        Task.Run(() =>
        {
            try
            {
                var run = Prepare();
                if (run == null)
                    Say("Put your A Link to the Past ROM (.sfc or .smc) into the Triforge folder\n(Files > On My iPhone > Triforge), then restart the app.");
                else
                    BeginInvokeOnMainThread(() => Play(run));
            }
            catch (Exception ex) { Fail(ex); }
        });
        return true;
    }

    private static string[] Prepare()
    {
        CopyFiles(Path.Combine(NSBundle.MainBundle.ResourcePath, "files"), s_folder);
        string profile = Path.Combine(s_folder, "Profiles", "Main");
        Directory.CreateDirectory(profile);
        string data = Path.Combine(profile, GameDataBuilder.FileName);
        string mark = Path.Combine(profile, "data.version");
        if (!File.Exists(data) || !File.Exists(mark) || File.ReadAllText(mark) != GameDataBuilder.Version.ToString())
        {
            string file = Directory.EnumerateFiles(s_folder).FirstOrDefault(f =>
                f.EndsWith(".sfc", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".smc", StringComparison.OrdinalIgnoreCase));
            if (file == null)
                return null;
            var rom = Rom.Load(file);
            File.WriteAllBytes(data, GameDataBuilder.Build(rom));
            string tables = Path.Combine(profile, GameDataBuilder.TablesFileName);
            byte[] own = GameDataBuilder.BuildTables(rom);
            if (own != null) File.WriteAllBytes(tables, own);
            else File.Delete(tables);
            File.WriteAllText(mark, GameDataBuilder.Version.ToString());
        }
        return new[] { "--profile", profile, "--assets", data };
    }

    private static void CopyFiles(string from, string to)
    {
        foreach (string source in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, source));
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(source, target, true);
        }
    }

    private void Play(string[] args)
    {
        try
        {
            LaunchArgs.Use(args);
            ProgramRun.Read(args);
            CrashReport.Device = UIDevice.CurrentDevice.Model;
            CrashReport.Watch();
            Presentation.Input.TouchPad.Density = (float)UIScreen.MainScreen.Scale;
            // iOS apps do not close themselves
            TriforgeEngine.Ended = () => Say("The game has ended. Close the app and open it again.");
            _engine = new TriforgeEngine();
            _engine.Content = new Triforge.Droid.EsContent(_engine.Services, _engine.Content.RootDirectory);
            _window.Hidden = true;
            _engine.Run();
        }
        catch (Exception ex) { Fail(ex); }
    }

    private void Say(string text) => BeginInvokeOnMainThread(() =>
    {
        _label.Text = text;
        _window.MakeKeyAndVisible();
    });

    private void Fail(Exception ex)
    {
        try { File.AppendAllText(s_folder + "crash.log", ex + "\n"); }
        catch (IOException) { }
        Say(ex.Message + "\n\n(details: crash.log)");
    }

    public override void OnResignActivation(UIApplication app)
    {
        try { _engine?.SaveNow(); }
        catch (Exception ex) { Console.WriteLine(ex); }
    }
}
