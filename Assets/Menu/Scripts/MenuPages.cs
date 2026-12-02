using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Coin.Menu
{
    internal sealed class MenuPages : MonoBehaviour
    {
        private const float TransitionSeconds = 0.68f;
        private static readonly Vector2 StartupSlide = new(-30f, 0f);
        private static readonly Vector2 LobbySlide = new(26f, 0f);

        [SerializeField] private CanvasGroup startup;
        [SerializeField] private Button multiplayer;
        [SerializeField] private MultiplayerLobby lobby;
        [SerializeField] private MenuShowcase showcase;
        [SerializeField] private RectTransform showcaseShadow;

        private CanvasGroup lobbyPage;
        private Vector2 shadowOrigin;
        private Vector2 shadowSize;
        private double transitionStarted;
        private bool lobbyRequested;
        private bool transitioning;

        private void Awake()
        {
            lobbyPage = lobby.GetComponent<CanvasGroup>();
            lobby.Build();
            shadowOrigin = showcaseShadow.anchoredPosition;
            shadowSize = showcaseShadow.sizeDelta;
            multiplayer.onClick.AddListener(OpenLobby);
            lobby.Back.onClick.AddListener(ReturnToStartup);
            MenuMotion.SamplePage(lobbyPage, LobbySlide, 0f);
            MenuMotion.EnableInput(lobbyPage, false);
        }

        private void OpenLobby()
        {
            if (transitioning || lobbyRequested)
                return;

            showcase.TakeOver();
            lobby.ResetView();
            BeginTransition(true);
        }

        private void ReturnToStartup()
        {
            if (transitioning || !lobbyRequested)
                return;

            BeginTransition(false);
        }

        private void BeginTransition(bool openLobby)
        {
            lobbyRequested = openLobby;
            transitioning = true;
            transitionStarted = Time.unscaledTimeAsDouble;
            EventSystem.current.SetSelectedGameObject(null);
            MenuMotion.EnableInput(startup, false);
            MenuMotion.EnableInput(lobbyPage, false);
            startup.gameObject.SetActive(true);
            lobbyPage.gameObject.SetActive(true);
        }

        private void Update()
        {
            if (!transitioning)
                return;

            float progress = (float)((Time.unscaledTimeAsDouble - transitionStarted) / TransitionSeconds);
            float blend = MenuMotion.Ease(lobbyRequested ? progress : 1f - progress);
            MenuMotion.SamplePage(startup, StartupSlide, 1f - blend);
            MenuMotion.SamplePage(lobbyPage, LobbySlide, blend);
            showcase.SetLobbyBlend(blend);
            showcaseShadow.anchoredPosition = Vector2.Lerp(shadowOrigin, new Vector2(1437f, -239f), blend);
            showcaseShadow.sizeDelta = Vector2.Lerp(shadowSize, new Vector2(250f, 54f), blend);

            if (progress < 1f)
                return;

            transitioning = false;
            if (lobbyRequested)
            {
                startup.gameObject.SetActive(false);
                MenuMotion.EnableInput(lobbyPage, true);
                EventSystem.current.SetSelectedGameObject(lobby.FirstOption.gameObject);
                if (Lan.CoinTrialDiagnostics.LobbyUi)
                    Debug.Log("[LAN UI] browser ready");
            }
            else
            {
                lobbyPage.gameObject.SetActive(false);
                MenuMotion.EnableInput(startup, true);
                EventSystem.current.SetSelectedGameObject(multiplayer.gameObject);
                showcase.ResumeCarousel();
            }
        }
    }
}
