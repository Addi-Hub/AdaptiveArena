using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public sealed class ArenaMainMenu : MonoBehaviour
{
    private enum Page { Home, Bots, Options, Training, Adaptive }

    public const string SceneName = "MainMenu";
    private const string VolumeKey = "Arena.MasterVolume";
    private static readonly Color Background = new Color(0.035f, 0.055f, 0.085f);
    private static readonly Color Accent = new Color(0.30f, 0.88f, 0.76f);
    private static readonly Color Muted = new Color(0.72f, 0.78f, 0.84f);

    public static bool UseBaselineBot { get; private set; }
    public static bool UseTrainedBot { get; private set; }
    private string botError;
    private string[] savedVersions;
    private int savedIndex;

    private Page page;
    private ArenaExperimentDashboard dashboard;
    private GUIStyle heading;
    private GUIStyle copy;
    private GUIStyle button;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSelection()
    {
        UseBaselineBot = false;
        UseTrainedBot = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void LoadVolume() => AudioListener.volume = PlayerPrefs.GetFloat(VolumeKey, 1f);

    private void Update()
    {
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            page = Page.Home;
    }

    private void OnGUI()
    {
        if (ArenaEvaluationSession.Watching || ArenaLearningInterfaceChecks.Busy || ArenaAdaptiveSession.Active != null) return;
        heading ??= TextStyle(49, FontStyle.Bold, Color.white);
        copy ??= TextStyle(19, FontStyle.Normal, Muted);
        button ??= new GUIStyle(GUI.skin.button) { fontSize = 20, fontStyle = FontStyle.Bold };

        Paint(new Rect(0, 0, Screen.width, Screen.height), Background);
        float scale = Mathf.Min(Screen.width / 900f, Screen.height / 550f);
        if (scale <= 0f)
            return;

        Matrix4x4 previous = GUI.matrix;
        float left = (Screen.width - 900f * scale) / 2f;
        float top = (Screen.height - 550f * scale) / 2f;
        GUI.matrix = Matrix4x4.TRS(new Vector3(left, top, 0), Quaternion.identity,
            new Vector3(scale, scale, 1)) * previous;

        Paint(new Rect(265, 61, 370, 4), Accent);
        switch (page)
        {
            case Page.Home: DrawHome(); break;
            case Page.Bots: DrawBots(); break;
            case Page.Options: DrawOptions(); break;
            case Page.Adaptive: DrawAdaptive(); break;
            case Page.Training:
                dashboard ??= new ArenaExperimentDashboard();
                dashboard.Draw(() => page = Page.Home, StartDuel);
                break;
        }

        if (page != Page.Home && page != Page.Training && Button(477, "Back"))
            page = Page.Home;
        GUI.matrix = previous;
    }

    private void DrawHome()
    {
        Title("ADAPTIVE ARENA", "DUEL  /  DODGE  /  SURVIVE");
        GUI.enabled = !ArenaSelfPlaySession.Busy && !ArenaEvaluationSession.Busy;
        if (Button(209, "Play vs Bot")) page = Page.Bots;
        GUI.enabled = true;

        if (Button(269, "Training")) page = Page.Training;
        if (Button(329, "Options")) page = Page.Options;
        if (Button(389, "Quit"))
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }

    private void DrawBots()
    {
        Title("CHOOSE A BOT", "DUEL OPPONENTS");
        if (Button(185, "Sparring Partner")) StartDuel(false);
        if (Button(245, "Baseline Bot")) StartDuel(true);
        if (Button(305, "Trained AI - frozen model"))
        {
            if (ArenaTrainedOpponent.TryPrepare(out botError))
            {
                ArenaExperimentStore.Create(ArenaTrainedOpponent.GameplaySettings());
                UseBaselineBot = false;
                UseTrainedBot = true;
                SceneManager.LoadScene("Arena");
            }
        }
        if (Button(365, "Adaptive AI - learn from my fights")) {savedVersions=null;savedIndex=0;page = Page.Adaptive;}
        GUI.Label(new Rect(60, 425, 780, 40), botError ?? "Frozen AI records only. Adaptive AI updates after it loses.", copy);
    }

    private void DrawAdaptive()
    {
        Title("ADAPTIVE AI", "EXPERIMENTAL PLAYER ADAPTATION");
        GUI.Label(new Rect(70, 185, 760, 92),
            "Sampled PPO policy. Learns after an AI loss. No match time limit.\n" +
            "R: next fight / restart. Esc: end and save the session.\n" +
            "New starts from baseline. Resume restores saved weights and optimizer.", copy);
        savedVersions ??= ArenaAdaptiveSession.SavedVersions();
        if(savedVersions.Length>0) {
            if(GUI.Button(new Rect(125,290,50,35),"<")) savedIndex=(savedIndex+savedVersions.Length-1)%savedVersions.Length;
            if(GUI.Button(new Rect(725,290,50,35),">")) savedIndex=(savedIndex+1)%savedVersions.Length;
            string chosen=savedVersions[savedIndex];
            GUI.Label(new Rect(180,280,540,65),System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(chosen)))+"\n"+System.IO.Path.GetFileName(chosen),copy);
        } else GUI.Label(new Rect(100,280,700,60),"No committed adaptive model saved yet.",copy);
        if (Button(350, "Start new adaptive session"))
        {
            UseTrainedBot = false; UseBaselineBot = false;
            ArenaAdaptiveSession.StartNew();
        }
        GUI.enabled=savedVersions.Length>0;
        if(Button(410,"Resume selected saved AI")) {
            UseTrainedBot=false;UseBaselineBot=false;
            ArenaAdaptiveSession.StartNew(savedVersions[savedIndex]);
        }
        GUI.enabled=true;
    }

    private void DrawOptions()
    {
        Title("OPTIONS", "AUDIO");
        GUI.Label(new Rect(265, 219, 370, 32),
            $"Master volume   {Mathf.RoundToInt(AudioListener.volume * 100f)}%", copy);
        float volume = GUI.HorizontalSlider(new Rect(265, 276, 370, 28), AudioListener.volume, 0f, 1f);
        if (!Mathf.Approximately(volume, AudioListener.volume))
        {
            AudioListener.volume = volume;
            PlayerPrefs.SetFloat(VolumeKey, volume);
        }
    }

    private void Title(string title, string subtitle)
    {
        GUI.Label(new Rect(90, 79, 720, 65), title, heading);
        GUI.Label(new Rect(90, 148, 720, 28), subtitle, copy);
    }

    private bool Button(float top, string label) => GUI.Button(new Rect(265, top, 370, 48), label, button);

    private static void StartDuel(bool baselineBot)
    {
        // Never mix subsequent scripted fights into a frozen-policy recording run.
        if (ArenaExperimentStore.ActiveRunId != null &&
            !string.IsNullOrEmpty(ArenaExperimentStore.Load(ArenaExperimentStore.ActiveRunId).policySha256))
            ArenaExperimentStore.Create(new ArenaExperimentSettings { mode = "gameplay-recording" });
        UseBaselineBot = baselineBot;
        UseTrainedBot = false;
        SceneManager.LoadScene("Arena");
    }

    private static GUIStyle TextStyle(int size, FontStyle weight, Color color)
    {
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = size,
            fontStyle = weight
        };
        style.normal.textColor = color;
        return style;
    }

    private static void Paint(Rect rect, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }
}
