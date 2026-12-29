using TMPro;
using UnityEngine;
using System.Collections;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    public static bool IsGamePaused { get; set; }
    public static Transform CurrentDestination;

    /// <summary>
    /// Whether interest point narration may be heard right now. It is open from the moment the
    /// player starts flying a leg until that leg's first challenge begins, and stays shut through
    /// the challenges, the arrival and the destination screen, so nothing talks over them. The next
    /// leg opens it again.
    ///
    /// This replaces the old IsPlayerCloseToAChallenge proximity flag, which measured distance to a
    /// challenge marker instead of asking whether a challenge had started: a challenge fires at its
    /// NotificationRange, 16-24 seconds out on a typical leg, while the flag only tripped 10 seconds
    /// out, leaving the first seconds of every challenge unguarded.
    /// </summary>
    public static bool AreInterestPointsOpen { get; private set; }

    [SerializeField] private Transform player;
    [Header("Event Channels")]
    [SerializeField] private FloatEventChannel moveSpeedChange_EC;

    [Header("UI Elements")]
    [SerializeField] private TMP_Text finalScoreText;
    [SerializeField] private SummaryPanelHandler summmaryCanvas;
    [SerializeField] private SummaryScoreHandler summaryScoreHandler;
    public DestinationHandler[] Destinations { get; set; }
    private int _destinationsReachedCount;
    private int _currentDestinationScore;
    private int _totalScore;
    private float _legDuration;
    private Camera _camera;

    private Coroutine _scoreCoroutine;
    private Coroutine _openInterestPointsCoroutine;

    private void Awake()
    {
        _camera = Camera.main;
        summmaryCanvas.gameObject.SetActive(false);
        _legDuration = GameSettingsManager.GetFloat("Game Settings", "LegDuration", 15);
        CloseInterestPoints();
    }

    private void OnEnable()
    {
        EventsRelay.OnScoreGain += HandleGotScore;
        EventsRelay.OnDestinationReached += HandleDestinationReached;
        EventsRelay.OnGameOver += HandleGameOver;
        EventsRelay.OnGamePause += HandleGamePaused;
        EventsRelay.OnStartScoreCountdown += HandleStartScoreCountdown;
        EventsRelay.OnShowDirection += HandleShowDirection;
    }

    private void OnDisable()
    {
        EventsRelay.OnScoreGain -= HandleGotScore;
        EventsRelay.OnDestinationReached -= HandleDestinationReached;
        EventsRelay.OnGameOver -= HandleGameOver;
        EventsRelay.OnGamePause -= HandleGamePaused;
        EventsRelay.OnStartScoreCountdown -= HandleStartScoreCountdown;
        EventsRelay.OnShowDirection -= HandleShowDirection;
    }

    private void Start()
    {
        HandleGotScore(0);
        ChangeMoveSpeedByLeg(player.position, Destinations[0].transform.position);
        CurrentDestination = Destinations[0].transform;
        _currentDestinationScore = Destinations[0].MaxScore;
        EventsRelay.OnGamePause.Invoke(true);
        EventsRelay.OnLegStart.Invoke(_destinationsReachedCount);
    }

    /// <summary>Called when the player starts flying a leg, see EventsRelay.OnStartScoreCountdown.</summary>
    public static void OpenInterestPoints() { AreInterestPointsOpen = true; }

    /// <summary>Called the moment a challenge actually begins, see ChallengeHandler.Notify.</summary>
    public static void CloseInterestPoints() { AreInterestPointsOpen = false; }
    public void GoToMainMenu(bool _isLoadingDestinationSelection)
    {
        MainMenuManager.IsLoadingDestinationSelection = _isLoadingDestinationSelection;
        SceneManager.LoadScene("Main Menu Scene");
    }

    private void HandleGotScore(int score)
    {
        _totalScore += score;
        EventsRelay.OnScoreChange.Invoke(_totalScore);
    }

    private void HandleDestinationReached(int destination)
    {
        _destinationsReachedCount++;

        if (_scoreCoroutine != null)
        {
            StopCoroutine(_scoreCoroutine);
            _scoreCoroutine = null;
        }

        EventsRelay.OnScoreGain.Invoke(_currentDestinationScore);

        bool isFinal = _destinationsReachedCount == LocationsManager.DestinationsCount;
        InfoScreenData data = LocationsManager.GetInfoScreenData(destination, isFinal);
        if (!isFinal)
        {
            //Interest points stay shut here on purpose: the destination narration is about to play
            //over this screen. They open again in HandleStartScoreCountdown, once the player
            //closes the screen and starts flying the next leg.
            _currentDestinationScore = Destinations[_destinationsReachedCount].MaxScore;
            ChangeMoveSpeedByLeg(Destinations[_destinationsReachedCount - 1].transform.position, Destinations[_destinationsReachedCount].transform.position);
            CurrentDestination = Destinations[_destinationsReachedCount].transform;
            EventsRelay.OnLegStart.Invoke(_destinationsReachedCount);
        }

        EventsRelay.OnLoadInfoScreen.Invoke(data);
    }
    private void HandleShowDirection()
    {
        Vector2 flatPlayerForward = new Vector2(_camera.transform.forward.x, _camera.transform.forward.z);
        float peripheralAngle = GameSettingsManager.GetFloat("Player Settings", "PeripheralAngle", 45f);

        Vector3 nextDestinationDirection = (Destinations[_destinationsReachedCount].transform.position - _camera.transform.position).normalized;
        Vector2 flatNextDestinationDirection = new Vector2(nextDestinationDirection.x, nextDestinationDirection.z);

        /*  Debug.DrawLine(_camera.transform.position, _camera.transform.position + new Vector3(flatPlayerForward.x, 0f, flatPlayerForward.y), Color.blue, 500000f);
          Debug.DrawLine(_camera.transform.position, _camera.transform.position + new Vector3(flatNextDestinationDirection.x, 0f, flatNextDestinationDirection.y), Color.yellow, 500000f);*/

        float destinationAngle = Vector2.Angle(flatPlayerForward, flatNextDestinationDirection);

        if (destinationAngle < peripheralAngle)
        {
            return;
        }

        Vector2 leftPeripheral = RotateVector(flatPlayerForward, peripheralAngle);
        Vector2 rightPeripheral = RotateVector(flatPlayerForward, -peripheralAngle);

        /* Debug.DrawLine(_camera.transform.position, _camera.transform.position + new Vector3(leftPeripheral.x, 0f, leftPeripheral.y), Color.red, 500000f);
         Debug.DrawLine(_camera.transform.position, _camera.transform.position + new Vector3(rightPeripheral.x, 0f, rightPeripheral.y), Color.green, 500000f); */

        float leftAngle = Vector2.Angle(leftPeripheral, flatNextDestinationDirection);
        float rightAngle = Vector2.Angle(rightPeripheral, flatNextDestinationDirection);

        string direction = leftAngle < rightAngle ? "Left" : "Right";
        EventsRelay.OnLoadDirectionPopup.Invoke(direction);
    }

    private void ChangeMoveSpeedByLeg(Vector3 positionA, Vector3 positionB)
    {
        Vector3 currentPosition = positionA;
        currentPosition.y = 0;
        Vector3 nextPosition;
        if (_destinationsReachedCount < LocationsManager.DestinationsCount)
        {
            nextPosition = positionB;
            nextPosition.y = 0;
            float distance = Vector3.Distance(currentPosition, nextPosition);
            float newMoveSpeed = distance / _legDuration;
            moveSpeedChange_EC.RaiseEvent(newMoveSpeed);
        }
    }

    private void HandleGamePaused(bool isPaused)
    {
        IsGamePaused = isPaused;
    }

    private void HandleGameOver()
    {
        HighscoresManager.Instance.UpdateUserHighscore(HighscoresManager.Instance.CurrentUserID, _totalScore);

        UserData firstPlace = HighscoresManager.Instance.Highscores.Users[0];
        UserData secondPlace = HighscoresManager.Instance.Highscores.Users[1];
        UserData thirdPlace = HighscoresManager.Instance.Highscores.Users[2];
        UserData currentUser = HighscoresManager.Instance.GetUserData(HighscoresManager.Instance.CurrentUserID);
        summaryScoreHandler.CreateNewScoreTab(1, HighscoresManager.Instance.GetUsername(firstPlace.ID), firstPlace.Highscore);
        summaryScoreHandler.CreateNewScoreTab(2, HighscoresManager.Instance.GetUsername(secondPlace.ID), secondPlace.Highscore);
        summaryScoreHandler.CreateNewScoreTab(3, HighscoresManager.Instance.GetUsername(thirdPlace.ID), thirdPlace.Highscore);
        summaryScoreHandler.CreateNewScoreTab(HighscoresManager.Instance.GetPosition(currentUser.ID), HighscoresManager.Instance.GetUsername(currentUser.ID), currentUser.Highscore, true);

        finalScoreText.text = string.Format("{0:0000}", _totalScore);
        summmaryCanvas.gameObject.SetActive(true);
        summmaryCanvas.StartCoroutine(summmaryCanvas.EnterAnimation());
    }

    /// <summary>
    /// Raised when the player actually starts flying a leg: by UIManager once the opening fade is
    /// over, and by InfoScreenHandler when the destination screen is closed. That is the one moment
    /// interest point narration becomes audible again.
    /// </summary>
    private void HandleStartScoreCountdown()
    {
        if (_openInterestPointsCoroutine != null) { StopCoroutine(_openInterestPointsCoroutine); }
        _openInterestPointsCoroutine = StartCoroutine(OpenInterestPointsWhenNarrationEnds());

        _scoreCoroutine = StartCoroutine(ScoreCoroutine());
    }

    /// <summary>
    /// The destination screen can be closed while its narration is still speaking: the continue
    /// button unlocks when the text finishes drawing, which can be well before the audio ends, and
    /// InfoScreenHandler.CloseScreen then fades the line out over AUDIO_FADE_DURATION rather than
    /// cutting it. So the leg's narration outlives the button press, and interest points have to
    /// wait for the narration source to fall silent rather than for the click.
    /// </summary>
    private IEnumerator OpenInterestPointsWhenNarrationEnds()
    {
        //Only the fade can still be sounding at this point, so this is a guard against a stuck
        //source, not a real wait.
        float timeout = GameSettingsManager.GetFloat("Game Settings", "AUDIO_FADE_DURATION", 1.5f) + 1f;

        while (timeout > 0f && AudioManager.Instance != null && AudioManager.Instance.IsNarrationAudible)
        {
            timeout -= Time.unscaledDeltaTime;
            yield return null;
        }

        OpenInterestPoints();
        _openInterestPointsCoroutine = null;
    }

    private IEnumerator ScoreCoroutine()
    {
        WaitForSeconds timer = new(GameSettingsManager.GetFloat("Score Settings", "TimeForScoreDeduction", 1f));
        float safeTime = _legDuration * GameSettingsManager.GetFloat("Score Settings", "DestinationMaxScoreMultiplier", 1.1f);

        //safe time to get max score
        while (safeTime > 0)
        {
            if (IsGamePaused) { yield return null; }

            safeTime -= Time.deltaTime;
            yield return null;
        }

        int scoreDeduction = GameSettingsManager.GetInt("Score Settings", "ScoreDeductionValue", 1);

        //losing score each deduction period
        while (_currentDestinationScore > 0)
        {
            if (IsGamePaused) { yield return null; }

            _currentDestinationScore -= scoreDeduction;
            yield return timer;
        }
    }
    private Vector2 RotateVector(Vector2 vector, float angle)
    {
        Vector2 normalVector = vector.normalized;
        float vectorAngle = Vector2.SignedAngle(Vector2.right, normalVector) + angle;

        float x = Mathf.Cos(Mathf.Deg2Rad * vectorAngle);
        float y = Mathf.Sin(Mathf.Deg2Rad * vectorAngle);
        return new Vector2(x, y);
    }

}
