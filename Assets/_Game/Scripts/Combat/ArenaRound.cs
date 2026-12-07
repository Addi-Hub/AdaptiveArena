using UnityEngine;

[DefaultExecutionOrder(100)]
public sealed class ArenaRound : MonoBehaviour
{
    public enum Outcome { InProgress, PlayerWin, OpponentWin, DoubleKnockout, Timeout }

    [SerializeField] private MeleeFighter player;
    [SerializeField] private MeleeFighter opponent;
    [SerializeField] private bool showHud = true;

    public Outcome Result { get; private set; }
    public event System.Action<Outcome> RoundEnded;
    public event System.Action RoundReset;
    private GUIStyle label;
    private GUIStyle number;
    private GUIStyle timer;

    private ArenaMatchRecorder recorder;
    private string startupError;
#if UNITY_EDITOR
    internal bool IsolatedAdaptiveCheck { get; set; }
#endif

    private void Start()
    {
#if UNITY_EDITOR
        if (IsolatedAdaptiveCheck) return; // Fixture rounds must never enter human research recordings.
#endif
        if (ArenaAdaptiveSession.Active != null)
        {
            ArenaAdaptiveSession.Active.Attach(this, player, opponent);
            return; // Adaptive decision traces have their own provenance and storage.
        }
        if (ArenaMainMenu.UseTrainedBot)
        {
            try { gameObject.AddComponent<ArenaTrainedOpponent>().Initialize(this, player, opponent); }
            catch (System.Exception error)
            {
                startupError = "Trained AI unavailable - " + error.Message + " (Esc: menu)";
                player.EndRound(); opponent.EndRound();
                enabled = true;
                return;
            }
        }
        recorder = gameObject.AddComponent<ArenaMatchRecorder>();
        recorder.Initialize(this, player, opponent);
    }

    private void FixedUpdate()
    {
        if (startupError != null || Result != Outcome.InProgress)
            return;

        if (!player.IsAlive || !opponent.IsAlive)
        {
            if (player.IsAlive == opponent.IsAlive)
                Result = Outcome.DoubleKnockout;
            else
                Result = player.IsAlive ? Outcome.PlayerWin : Outcome.OpponentWin;
        }


        if (Result != Outcome.InProgress)
        {
            player.EndRound();
            opponent.EndRound();
            RoundEnded?.Invoke(Result);
        }
    }

    public void ResetRound()
    {
        if (startupError != null) return;
        player.ResetForRound(Vector2.right);
        opponent.ResetForRound(Vector2.left);
        Result = Outcome.InProgress;
        RoundReset?.Invoke();
    }

    private void OnGUI()
    {
        if (!showHud)
            return;

        label ??= MakeStyle(15);
        number ??= MakeStyle(20);
        timer ??= MakeStyle(38);

        float scale = Mathf.Min(Screen.width / 960f, Screen.height / 540f);
        if (scale <= 0f)
            return;

        float width = Screen.width / scale - (ArenaAdaptiveSession.Active != null ? ArenaAdaptiveSession.SidebarWidth : 0f);
        float height = Screen.height / scale;
        Matrix4x4 previousMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f)) * previousMatrix;

        float barWidth = (width - 160f) / 2f;
        DrawFighter(new Rect(24, 34, barWidth, 28), player, "PLAYER", false,
            new Color(0.18f, 0.83f, 0.75f));
        DrawFighter(new Rect(width - 24f - barWidth, 34, barWidth, 28), opponent, ArenaAdaptiveSession.Active != null ? "ADAPTIVE AI" : ArenaMainMenu.UseTrainedBot ? "TRAINED AI" : "OPPONENT", true,
            new Color(0.98f, 0.40f, 0.37f));

        GUI.Label(new Rect(width / 2f - 70f, 17, 140f, 40f), "DUEL", timer);
        if (startupError != null)
            GUI.Label(new Rect(24, height / 2f, width - 48, 60), startupError, label);
        else if (ArenaMainMenu.UseTrainedBot)
            GUI.Label(new Rect(24, height - 60, width - 48, 25), "FROZEN AI  |  MIRRORED CONTROLS  |  LEARNING OFF  |  ESC: MENU", label);
        if (recorder != null && recorder.Error != null)
            GUI.Label(new Rect(24, height - 38, width - 48, 30), "Recording failed - " + recorder.Error, label);

        if (Result != Outcome.InProgress)
        {
            Rect panel = new Rect(width / 2f - 180f, height / 2f - 49f, 360, 98);
            Fill(panel, new Color(0.04f, 0.06f, 0.09f, 0.96f));
            string message = Result switch
            {
                Outcome.PlayerWin => "You win",
                Outcome.OpponentWin => "Opponent wins",
                Outcome.DoubleKnockout => "Double knockout - both win",
                _ => "Draw — time expired"
            };
            GUI.Label(new Rect(panel.x, panel.y + 8f, panel.width, 45), message, number);
            GUI.Label(new Rect(panel.x, panel.y + 54f, panel.width, 27), "R   RESTART", label);
        }

        GUI.matrix = previousMatrix;
    }

    private void DrawFighter(Rect bar, MeleeFighter fighter, string title, bool right, Color accent)
    {
        label.alignment = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        GUI.Label(new Rect(bar.x, bar.y - 24, bar.width, 22), title, label);
        Fill(bar, new Color(0.06f, 0.08f, 0.11f, 0.97f));
        Rect inner = new Rect(bar.x + 3f, bar.y + 3f, bar.width - 6f, bar.height - 6f);
        Fill(inner, new Color(0.19f, 0.13f, 0.17f));
        float fillWidth = inner.width * fighter.Health / fighter.MaxHealth;
        Fill(new Rect(right ? inner.xMax - fillWidth : inner.x, inner.y, fillWidth, inner.height), accent);
        Rect score = new Rect(bar.center.x - 54f, bar.y + 3f, 108f, bar.height - 6f);
        Fill(score, new Color(0.04f, 0.06f, 0.09f, 0.84f));
        GUI.Label(score, $"{fighter.Health} / {fighter.MaxHealth}", number);

        string dodge = fighter.IsDodging ? "DODGING" : fighter.IsDodgeReady ? "DODGE READY" : "DODGE COOLDOWN";
        if (Result != Outcome.InProgress)
            dodge = "ROUND OVER";
        string heal = fighter.IsHealing ? "HEALING" : $"HEALS {fighter.HealCharges}";
        GUI.Label(new Rect(bar.x, bar.yMax + 3, bar.width, 21), $"{heal}     {dodge}", label);
        label.alignment = TextAnchor.MiddleCenter;
    }

    private static GUIStyle MakeStyle(int size)
    {
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = size,
            fontStyle = FontStyle.Bold
        };
        style.normal.textColor = Color.white;
        return style;
    }

    private static void Fill(Rect rect, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }
}
