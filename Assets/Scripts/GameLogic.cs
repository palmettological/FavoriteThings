using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public class Player
{
	public string m_name;
	public int m_giftCount = 0;
	public bool m_presented = false;


	public Player()
	{
	}

	public Player(Player other)
	{
		m_name = other.m_name;
		m_giftCount = other.m_giftCount;
		m_presented = other.m_presented;
	}
}

public class Round
{
	public int m_presenter = -1;
	public int[] m_receivers;
}

public class GameLogic : MonoBehaviour
{
	public int m_giftCount = 4;
	[Tooltip("Most gifts per person allowed on the setup screen. Extra recipient slots are added at startup to match.")]
	public int m_maxGiftCount = 7;
	public int m_maxDifference = 2;
	public List<string> names;

	public TextMaster m_presenterName;
	public Transform m_receiverNames;

	public GameObject m_presenter;
	public GameObject m_recipients;
	public GameObject m_start;
	public GameObject m_merryChristmas;

	[Tooltip("Set from the setup screen each party; shown in the debug panel (press 8).")]
	public int m_seed = -1;
	public bool m_debug = false;

	private List<Player> m_players = new List<Player>();
	private Round[] m_rounds;

	private int m_round = -1;

	private const float PanelWidth = 400f;
	private const float Padding = 10f;
	private const float LineHeight = 32f;

	private GUIStyle m_guiStyle;
	private GUIStyle m_guiStyleGreen;

	private int m_stageCount = 0;

	private string m_sanityCheck;

	private bool m_started = false;

	public int ReceiverSlotCount => m_receiverNames != null ? m_receiverNames.childCount : 0;
	public TMP_FontAsset TitleFont =>
		m_presenterName != null ? m_presenterName.GetComponent<TextMeshProUGUI>()?.font : null;

	static public List<string> m_shuffleNames = new List<string>();

	private void Awake()
	{
		names ??= new List<string>();

		AddReceiverSlots();

		if (GetComponent<SetupScreen>() == null)
			gameObject.AddComponent<SetupScreen>();
	}

	private void Start()
	{
		// nothing is shown until the guest list is entered on the setup screen
		ClearTheBoard();
		m_presenter.SetActive(false);
		m_recipients.SetActive(false);
		m_start.SetActive(false);
		m_merryChristmas.SetActive(false);
	}

	// The scene has a few hand-placed recipient slots; clone the last one, continuing
	// the same step between the last two, until there's one slot per gift.
	private void AddReceiverSlots()
	{
		int count = m_receiverNames.childCount;
		if (count < 2)
			return;

		var last = (RectTransform)m_receiverNames.GetChild(count - 1);
		var prev = (RectTransform)m_receiverNames.GetChild(count - 2);
		Vector2 step = last.anchoredPosition - prev.anchoredPosition;

		while (m_receiverNames.childCount < m_maxGiftCount)
		{
			var slot = (RectTransform)Instantiate(last, m_receiverNames);
			slot.anchoredPosition = last.anchoredPosition + step;
			slot.name = (m_receiverNames.childCount).ToString();
			last = slot;
		}
	}

	public void BeginGame(List<string> newNames, int giftCount, int seed)
	{
		m_seed = seed;
		names = new List<string>(newNames);
		m_giftCount = giftCount;

		m_round = -1;
		m_stageCount = 0;

		Random.InitState(m_seed);

		m_players.Clear();
		m_shuffleNames.Clear();
		ComputeTheGame();

		if (!IsScheduleValid())
		{
			m_sanityCheck = "Schedule check failed!";
			m_debug = true;
		}

		ClearTheBoard();
		ShowRound();

		m_started = true;
	}

	void OnGUI()
	{
		if (!m_debug)
			return;
		if (m_guiStyle == null)
		{
			m_guiStyle = new GUIStyle(GUI.skin.label);
			m_guiStyle.fontSize = 18;              // ← change this
			m_guiStyle.alignment = TextAnchor.MiddleLeft;
			m_guiStyle.normal.textColor = Color.red;

			m_guiStyleGreen = new GUIStyle(GUI.skin.label);
			m_guiStyleGreen.fontSize = 18;              // ← change this
			m_guiStyleGreen.alignment = TextAnchor.MiddleLeft;
			m_guiStyleGreen.normal.textColor = Color.green;
		}

		float x = Screen.width - PanelWidth - Padding;
		float y = Padding;

		// Optional background box
		GUI.Box(
			new Rect(x - 5, y - 5, PanelWidth + 10, (m_players.Count + 1) * LineHeight + 30),
			$"Players  (seed {m_seed})"
		);

		y += 20f;

		for (int i = 0; i < m_players.Count; i++)
		{
			Player p = m_players[i];

			string line =
				$"{i}. {p.m_name}  |  Gifts: {p.m_giftCount}  |  Presented: {p.m_presented}";

			GUI.Label(
				new Rect(x, y, PanelWidth, LineHeight),
				line,
				(m_players[i].m_presented && m_players[i].m_giftCount == m_giftCount) ? m_guiStyleGreen : m_guiStyle
			);

			y += LineHeight;
		}

		GUI.Label(
			new Rect(x, y, PanelWidth, LineHeight),
			m_sanityCheck,
			m_guiStyle
		);
	}

	private void ClearTheBoard()
	{
		//m_presenterTitle.text = "";
		m_presenterName.gameObject.SetActive(false);

		for (int i = 0; i < m_receiverNames.childCount; ++i)
		{
			var child = m_receiverNames.GetChild(i);
			child.gameObject.SetActive(false);
		}
	}

	private void Update()
	{
		var keyboard = Keyboard.current;
		if (keyboard == null || !m_started)
			return;

		if (keyboard.escapeKey.wasPressedThisFrame)
		{
			Exit();
		}

		if (keyboard.spaceKey.wasPressedThisFrame)
		{
			OnSpace();
		}

		if (keyboard.leftArrowKey.wasPressedThisFrame)
		{
			OnLeft();
		}

		if (keyboard.rightArrowKey.wasPressedThisFrame)
		{
			OnRight();
		}

		if (keyboard.digit8Key.wasPressedThisFrame)
		{
			m_debug = !m_debug;
		}

	}

	private void OnSpace()
	{
		IncrementStageCount();
	}

	private void OnLeft()
	{
		DecrementStageCount();
	}
	private void OnRight()
	{
		IncrementStageCount();
	}

	private void IncrementStageCount()
	{
		if (m_round < 0)
		{
			m_round = 0;
			m_stageCount = 0;
		}
		else
		{
			m_stageCount++;
			if (m_stageCount > m_giftCount)
			{
				m_stageCount = 0;
				m_round++;
			}
		}

		ShowRound();
	}
	private void DecrementStageCount()
	{
		m_round--;
		m_stageCount = 0;

		ShowRound();
	}


	private void ComputeTheGame()
	{
		// build the players
		foreach (var s in names)
		{
			var player = new Player
			{
				m_name = s,
				m_giftCount = 0
			};

			m_players.Add(player);

			m_shuffleNames.Add(s);
		}

		var first = m_players[0];
		m_players.RemoveAt(0);

		for (int k = 0; k < m_players.Count; ++k)
		{
			for (int i = m_players.Count - 1; i > 0; i--)
			{
				int j = Random.Range(0, i + 1);
				(m_players[i], m_players[j]) = (m_players[j], m_players[i]);
			}
		}
		m_players.Insert(0, first);


		int n = m_players.Count;

		// gives[r, p]: does the presenter of round r give a gift to player p?
		// Start from a pattern that already follows every rule: each presenter
		// gives to the next m_giftCount presenters, wrapping around to the host.
		var gives = new bool[n, n];
		var swappable = new List<int>[n]; // round r's gifts other than the fixed next-presenter one
		for (int r = 0; r < n; ++r)
		{
			swappable[r] = new List<int>();
			for (int k = 1; k <= m_giftCount; ++k)
			{
				int p = (r + k) % n;
				gives[r, p] = true;
				if (!IsNextPresenter(r, p))
					swappable[r].Add(p);
			}
		}

		// Shuffle it with swaps that keep every rule intact: round a's gift to x and
		// round b's gift to y become a->y and b->x. Everyone still gets exactly
		// m_giftCount gifts, no one appears twice in a round, no one gives to themselves,
		// and the next presenter is always among each round's receivers.
		int swaps = n * m_giftCount * 100;
		for (int t = 0; t < swaps; ++t)
		{
			int a = Random.Range(0, n);
			int b = Random.Range(0, n);
			if (a == b || swappable[a].Count == 0 || swappable[b].Count == 0)
				continue;

			int ix = Random.Range(0, swappable[a].Count);
			int iy = Random.Range(0, swappable[b].Count);
			int x = swappable[a][ix];
			int y = swappable[b][iy];

			if (y == a || x == b || gives[a, y] || gives[b, x])
				continue;

			gives[a, x] = gives[b, y] = false;
			gives[a, y] = gives[b, x] = true;
			swappable[a][ix] = y;
			swappable[b][iy] = x;
		}

		// turn it into rounds: the rest in random order, then the next presenter drawn
		// last, so their name leads straight into their own turn
		m_rounds = new Round[n];
		for (int r = 0; r < n; ++r)
		{
			var others = new List<int>();
			for (int p = 0; p < n; ++p)
			{
				if (gives[r, p] && !IsNextPresenter(r, p))
					others.Add(p);
			}

			for (int i = others.Count - 1; i > 0; i--)
			{
				int j = Random.Range(0, i + 1);
				(others[i], others[j]) = (others[j], others[i]);
			}

			var round = new Round
			{
				m_presenter = r,
				m_receivers = new int[m_giftCount]
			};
			m_players[r].m_presented = true;

			int slot = 0;
			foreach (int p in others)
				round.m_receivers[slot++] = p;
			if (r + 1 < n)
				round.m_receivers[slot++] = r + 1;

			m_rounds[r] = round;
		}

		ComputeGiftCounts(); // fills in per-player counts for the debug panel
		m_sanityCheck = "";
	}

	private bool IsNextPresenter(int round, int player)
	{
		return round + 1 < m_players.Count && player == round + 1;
	}

	// every round: a presenter, all slots filled, no one twice, presenter not receiving;
	// every player: exactly m_giftCount gifts
	private bool IsScheduleValid()
	{
		var seen = new HashSet<int>();
		foreach (var round in m_rounds)
		{
			if (round.m_presenter < 0)
				return false;

			seen.Clear();
			seen.Add(round.m_presenter);
			foreach (int index in round.m_receivers)
			{
				if (index < 0 || !seen.Add(index))
					return false;
			}
		}

		return ComputeGiftCounts() == 0;
	}

	private int ComputeGiftCounts()
	{
		for (int i = 0; i < m_players.Count; ++i)
			m_players[i].m_giftCount = 0;

		for (int i = 0; i < m_rounds.Length; ++i)
		{
			for (int j = 0; j < m_giftCount; ++j)
			{
				int index = m_rounds[i].m_receivers[j];

				if (index >= 0)
					m_players[index].m_giftCount++;
			}
		}

		int notDone = 0;

		for (int i = 0; i < m_players.Count; ++i)
		{
			if (m_players[i].m_giftCount != m_giftCount)
				++notDone;
		}

		return notDone;
	}

	private void ShowRound()
	{
		if (m_round < 0)
		{
			m_presenter.SetActive(false);
			m_recipients.SetActive(false);
			m_start.SetActive(true);
			m_merryChristmas.SetActive(false);
			m_round = -1;
			m_stageCount = 0;
			return;
		}

		if (m_round >= m_rounds.Length)
		{
			m_presenter.SetActive(false);
			m_recipients.SetActive(false);
			m_start.SetActive(false);
			m_merryChristmas.SetActive(true);
			m_round = m_rounds.Length;
			m_stageCount = 0;
			return;
		}

		m_presenter.SetActive(true);
		m_recipients.SetActive(true);
		m_start.SetActive(false);
		m_merryChristmas.SetActive(false);

		var round = m_rounds[m_round];

		if (m_stageCount == 0)
		{
			string name;
			if (round.m_presenter >= 0)
				name = m_players[round.m_presenter].m_name;
			else
				name = "null";
			m_presenterName.Show(name);

			for (int i = 0; i < m_receiverNames.childCount && i < round.m_receivers.Length; ++i)
			{
				var text = m_receiverNames.GetChild(i).GetComponent<TextMaster>();
				text.Hide();
			}
		}
		else
		{
			for (int i = 0; i < m_receiverNames.childCount && i < round.m_receivers.Length; ++i)
			{
				if (i + 1 == m_stageCount)
				{
					var text = m_receiverNames.GetChild(i).GetComponent<TextMaster>();

					if (round.m_receivers[i] < 0)
					{
						text.Show("null");
					}
					else
					{
						text.ShuffleShow(m_players[round.m_receivers[i]].m_name);
					}
				}
			}
		}
	}

	private void Exit()
	{
		if (m_round < 0 || m_round >= m_rounds.Length)
		{
#if UNITY_EDITOR
			// Stop play mode in the editor
			UnityEditor.EditorApplication.isPlaying = false;
#else
			// Quit the built application
			Application.Quit();
#endif
		}
	}
}

