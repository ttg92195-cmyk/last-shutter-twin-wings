// Unity -batchmode -quit -buildTarget Android -executeMethod BuildTwinWingsAndroid.BuildAndroid
// Runs inside the game-ci unity-builder container (unityci/editor:*-android-*).
// Generates the same temporary TwinWingPackets Resources the WebGL flow uses,
// applies the Android player settings, and produces a signed, side-loadable APK.
using System;
using System.IO;
using System.Linq;
// NOTE: System.Diagnostics is deliberately NOT imported - UnityEngine is,
// and an unqualified Debug would be ambiguous (CS0104). Process types are
// used fully qualified in RunKeytool below.
using LastShutter;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildTwinWingsAndroid
{
    const string Scene = "Assets/Scenes/Pharmacy.unity";
    const string Target = "build/Android/LastShutter-TwinWings.apk";
    const string Packets = "Assets/Resources/" + PacketIO.Prefix;
    static readonly string[] Inputs = {
        "AtriumClock.bytes", "AtriumFountain.bytes", "ClosingShift.bytes", "ClosingShiftBM.bytes", "MallFixtures.bytes",
        "NightCity/District.bytes", "NightCity/District.png", "NightCity/Petronas.bytes",
        "RealMallSurfaces.bytes", "ShopAccess.bytes", "Lif17.png"
    };

    public static void BuildAndroid()
    {
        // First line on purpose: proves in the CI log that -executeMethod was
        // reached at all (Build #6 silence was indistinguishable from a hang).
        Debug.Log("TW24_ENTER BuildAndroid batch=" + Application.isBatchMode +
            " target=" + EditorUserBuildSettings.activeBuildTarget);
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new Exception("Twin Wings Android build must run with -buildTarget Android.");
        if (!File.Exists(Scene)) throw new Exception("Missing " + Scene);
        foreach (string name in Inputs)
            if (!File.Exists("Assets/StreamingAssets/" + name))
                throw new Exception("Missing input " + name);

        ApplyAndroidPlayerSettings();
        ConfigureSigning();

        string generated = Packets.TrimEnd('/');
        if (Directory.Exists(generated))
            throw new Exception("Reserved temporary packet directory already exists: " + generated);

        try
        {
            // Same byte-for-byte packet import contract as BuildTwinWings.Build.
            Directory.CreateDirectory(Packets + "NightCity");
            foreach (string name in Inputs)
                File.Copy("Assets/StreamingAssets/" + name, "Assets/Resources/" + PacketIO.ResourceKey(name) + ".bytes", true);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            long size = 0;
            foreach (string name in Inputs)
            {
                var packet = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Resources/" + PacketIO.ResourceKey(name) + ".bytes");
                byte[] original = File.ReadAllBytes("Assets/StreamingAssets/" + name);
                if (!packet || !original.SequenceEqual(packet.bytes))
                    throw new Exception("Import did not preserve " + name);
                size += original.Length;
            }
            Debug.Log($"TWINS_PACKETS_OK count={Inputs.Length} bytes={size}");

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                locationPathName = Target,
                target = BuildTarget.Android,
                options = BuildOptions.None
            });
            if (report == null || report.summary.result != BuildResult.Succeeded)
                throw new Exception("Twin Wings Android build failed. See the player build log.");
            Debug.Log($"TWINS_ANDROID_OK size={report.summary.totalSize} time={report.summary.totalTime}");
        }
        finally
        {
            if (AssetDatabase.IsValidFolder(generated))
                if (!AssetDatabase.DeleteAsset(generated))
                    Debug.LogWarning("Could not remove temporary imports: " + generated);
            AssetDatabase.SaveAssets();
        }
    }

    static void ApplyAndroidPlayerSettings()
    {
        PlayerSettings.companyName = "Risterz";
        PlayerSettings.productName = "Last Shutter: Twin Wings";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.risterz.lastshuttertwinwings");
        PlayerSettings.bundleVersion = "24.0";
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
        PlayerSettings.Android.forceInternetPermission = true;
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.runInBackground = true;
        Debug.Log("TW24_PLAYER_OK backend=IL2CPP arch=ARM64 minSdk=26 id=com.risterz.lastshuttertwinwings");
    }

    // The workflow exports TW_KEYSTORE_* from a cached self-signed keystore so every
    // build shares one signature and can install updates over previous APKs.
    static void ConfigureSigning()
    {
        string path = Environment.GetEnvironmentVariable("TW_KEYSTORE_PATH");
        string pass = Environment.GetEnvironmentVariable("TW_KEYSTORE_PASS");
        string alias = Environment.GetEnvironmentVariable("TW_KEYSTORE_ALIAS") ?? "twinwings";
        if (string.IsNullOrEmpty(pass))
        {
            // Local-editor fallback: create a self-signed keystore next to the Library.
            path = "Temp/twAndroid.keystore";
            pass = "lastshutter";
            if (!File.Exists(path)) RunKeytool(path, pass, alias);
        }
        if (!File.Exists(path))
        {
            Debug.LogWarning("TW24_SIGN no keystore found; Unity will use its debug keystore.");
            return;
        }
        // Unity 6 moved the custom keystore from EditorUserBuildSettings to
        // PlayerSettings.Android (the old properties were removed).
        PlayerSettings.Android.useCustomKeystore = true;
        PlayerSettings.Android.keystoreName = path;
        PlayerSettings.Android.keystorePass = pass;
        PlayerSettings.Android.keyaliasName = alias;
        PlayerSettings.Android.keyaliasPass = pass;
        Debug.Log("TW24_SIGN keystore=" + path + " alias=" + alias);
    }

    static void RunKeytool(string path, string pass, string alias)
    {
        string editor = EditorApplication.applicationPath;
        string keytool = Path.Combine(editor, "..", "PlaybackEngines/AndroidPlayer/Tools/OpenJDK/Linux/bin/keytool");
        if (!File.Exists(keytool)) keytool = "keytool";
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = keytool,
                Arguments = "-genkeypair -v -keystore \"" + path + "\" -alias " + alias +
                    " -keyalg RSA -keysize 2048 -validity 10000 -storepass " + pass +
                    " -keypass " + pass +
                    " -dname \"CN=Last Shutter Twin Wings, OU=Game, O=Risterz, L=Kuala Lumpur, C=MY\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            using var process = System.Diagnostics.Process.Start(psi);
            process?.WaitForExit(60000);
            Debug.Log("TW24_SIGN generated fallback keystore " + path);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("TW24_SIGN keytool failed: " + ex.Message);
        }
    }
}
