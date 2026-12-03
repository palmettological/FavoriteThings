using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Guest list screen shown before the party starts. Builds its own UI at runtime,
// remembers the last list in PlayerPrefs, and hands off to GameLogic.BeginGame.
// The seed actually used is written to last-seed.txt the moment a party starts,
// so a crashed or unplugged party can be replayed exactly.
[RequireComponent(typeof(GameLogic))]
public class SetupScreen : MonoBehaviour
{
	private const string NamesKey = "FT_Names";
	private const string GiftCountKey = "FT_GiftCount";
	private const string LastSeedKey = "FT_LastSeed";
	private const string SeedFileName = "last-seed.txt";
	private const string SeedLinePrefix = "Seed: ";
	private const int MinGiftCount = 2;

	private GameLogic m_gameLogic;
	private GameObject m_canvas;
	private TMP_InputField m_namesField;
	private TMP_InputField m_giftField;
	private TMP_InputField m_seedField;
	private Button m_previousSeedButton;
	private TextMeshProUGUI m_previousSeedLabel;
	private TextMeshProUGUI m_errorText;
	private TMP_FontAsset m_titleFont;
	private TMP_FontAsset m_bodyFont;

	private static readonly Vector2 OutlineSize = new Vector2(3f, 3f);

	private void Start()
	{
		m_gameLogic = GetComponent<GameLogic>();
		m_titleFont = m_gameLogic.TitleFont != null ? m_gameLogic.TitleFont : TMP_Settings.defaultFontAsset;
		m_bodyFont = TMP_Settings.defaultFontAsset;

		BuildUI();
		LoadSaved();

		EventSystem.current?.SetSelectedGameObject(m_namesField.gameObject);
		m_namesField.ActivateInputField();
	}

	private void Update()
	{
		if (m_canvas == null || !m_canvas.activeSelf)
			return;

		var keyboard = Keyboard.current;
		if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame)
			return;

		// first Esc leaves the text box, second Esc quits
		var es = EventSystem.current;
		if (es != null && es.currentSelectedGameObject != null)
		{
			es.SetSelectedGameObject(null);
			return;
		}

#if UNITY_EDITOR
		UnityEditor.EditorApplication.isPlaying = false;
#else
		Application.Quit();
#endif
	}

	// ---------------------------------------------------------------- data

	private void LoadSaved()
	{
		string names = PlayerPrefs.GetString(NamesKey, null);
		if (string.IsNullOrEmpty(names))
			names = string.Join("\n", m_gameLogic.names);

		int gifts = PlayerPrefs.GetInt(GiftCountKey, m_gameLogic.m_giftCount);

		m_namesField.text = names;
		m_giftField.text = gifts.ToString();
		m_seedField.text = "0";

		int previous = LoadPreviousSeed();
		m_previousSeedButton.interactable = previous != 0;
		m_previousSeedLabel.text = previous != 0 ? $"Use previous seed ({previous})" : "No previous seed";
	}

	// The text file is the first choice: it's flushed straight to disk, while the
	// registry (PlayerPrefs) may not survive a sudden power-off.
	private int LoadPreviousSeed()
	{
		try
		{
			string path = SeedFilePath();
			if (File.Exists(path))
			{
				foreach (var line in File.ReadAllLines(path))
				{
					if (line.StartsWith(SeedLinePrefix) &&
						int.TryParse(line.Substring(SeedLinePrefix.Length).Trim(), out int fileSeed) && fileSeed != 0)
						return fileSeed;
				}
			}
		}
		catch (Exception e)
		{
			Debug.LogWarning($"Couldn't read {SeedFileName}: {e.Message}");
		}

		return PlayerPrefs.GetInt(LastSeedKey, 0);
	}

	private void OnPreviousSeedClicked()
	{
		int previous = LoadPreviousSeed();
		if (previous != 0)
			m_seedField.text = previous.ToString();
	}

	// next to the .exe in a build, the project folder in the editor;
	// falls back to Unity's per-user data folder if that isn't writable
	private static string SeedFilePath()
	{
		string beside = Path.Combine(Path.GetDirectoryName(Application.dataPath), SeedFileName);
		if (File.Exists(beside) || IsWritable(Path.GetDirectoryName(beside)))
			return beside;
		return Path.Combine(Application.persistentDataPath, SeedFileName);
	}

	private static bool IsWritable(string folder)
	{
		try
		{
			string probe = Path.Combine(folder, ".ft_write_test");
			File.WriteAllText(probe, "");
			File.Delete(probe);
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static void WriteSeedFile(int seed, int gifts, List<string> names)
	{
		var text = new StringBuilder();
		text.AppendLine("Favorite Things - last party");
		text.AppendLine($"Started: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
		text.AppendLine(SeedLinePrefix + seed);
		text.AppendLine($"Gifts each: {gifts}");
		text.AppendLine("Names (this exact order, host first):");
		foreach (var name in names)
			text.AppendLine(name);

		string path = SeedFilePath();
		try
		{
			using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
			{
				byte[] bytes = Encoding.UTF8.GetBytes(text.ToString());
				stream.Write(bytes, 0, bytes.Length);
				stream.Flush(true); // force it onto the disk now, not whenever Windows gets around to it
			}
			Debug.Log($"Seed {seed} written to {path}");
		}
		catch (Exception e)
		{
			Debug.LogError($"Couldn't write {path}: {e.Message}");
		}
	}

	private void OnStartClicked()
	{
		var names = new List<string>();
		var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (var raw in m_namesField.text.Split('\n'))
		{
			string name = raw.Trim();
			if (name.Length == 0)
				continue;
			if (!seen.Add(name))
			{
				ShowError($"\"{name}\" is on the list twice.");
				return;
			}
			names.Add(name);
		}

		int maxGifts = Mathf.Max(MinGiftCount, m_gameLogic.ReceiverSlotCount);
		if (!int.TryParse(m_giftField.text.Trim(), out int gifts) || gifts < MinGiftCount || gifts > maxGifts)
		{
			ShowError($"Gifts each must be between {MinGiftCount} and {maxGifts}.");
			return;
		}

		int minPlayers = gifts + 1;
		if (names.Count < minPlayers)
		{
			ShowError($"With {gifts} gifts each you need at least {minPlayers} people.");
			return;
		}

		string seedText = m_seedField.text.Trim();
		int seed = 0;
		if (seedText.Length > 0 && !int.TryParse(seedText, out seed))
		{
			ShowError("Seed must be a whole number (0 means random).");
			return;
		}

		// 0 means pick one; the seed actually used is what gets remembered
		if (seed == 0)
			seed = new System.Random().Next(1, 1000000000);

		WriteSeedFile(seed, gifts, names);

		PlayerPrefs.SetString(NamesKey, string.Join("\n", names));
		PlayerPrefs.SetInt(GiftCountKey, gifts);
		PlayerPrefs.SetInt(LastSeedKey, seed);
		PlayerPrefs.Save();

		EventSystem.current?.SetSelectedGameObject(null);
		m_canvas.SetActive(false);
		m_gameLogic.BeginGame(names, gifts, seed);
	}

	private void ShowError(string message)
	{
		m_errorText.text = message;
	}

	// ---------------------------------------------------------------- UI

	private void BuildUI()
	{
		m_canvas = new GameObject("Setup Canvas", typeof(RectTransform));
		var canvas = m_canvas.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = 100;
		var scaler = m_canvas.AddComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1920, 1080);
		scaler.matchWidthOrHeight = 0.5f;
		m_canvas.AddComponent<GraphicRaycaster>();

		// dim the scene behind
		var bg = CreateRect("Background", m_canvas.transform);
		Stretch(bg);
		bg.gameObject.AddComponent<Image>().color = new Color(0.05f, 0.12f, 0.08f, 0.92f);

		var title = CreateText("Title", bg, "Guest List", m_titleFont, 110, Color.white);
		Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -40), new Vector2(1200, 150));

		var hint = CreateText("Hint", bg, "One name per line. The first name is the host and presents first.",
			m_bodyFont, 30, new Color(1f, 1f, 1f, 0.75f));
		Place(hint.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -190), new Vector2(1200, 50));

		m_namesField = CreateInputField("Names", bg, 34, true);
		Place((RectTransform)m_namesField.transform, new Vector2(0.5f, 1f), new Vector2(0, -250), new Vector2(700, 480));

		var giftLabel = CreateText("Gifts Label", bg, "Gifts each:", m_bodyFont, 34, Color.white);
		giftLabel.alignment = TextAlignmentOptions.MidlineRight;
		Place(giftLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(-360, -755), new Vector2(200, 60));

		m_giftField = CreateInputField("Gift Count", bg, 34, false);
		m_giftField.contentType = TMP_InputField.ContentType.IntegerNumber;
		m_giftField.characterLimit = 2;
		Place((RectTransform)m_giftField.transform, new Vector2(0.5f, 1f), new Vector2(-195, -755), new Vector2(100, 60));

		var seedLabel = CreateText("Seed Label", bg, "Seed (0 = random):", m_bodyFont, 34, Color.white);
		seedLabel.alignment = TextAlignmentOptions.MidlineRight;
		Place(seedLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(40, -755), new Vector2(320, 60));

		m_seedField = CreateInputField("Seed", bg, 34, false);
		m_seedField.contentType = TMP_InputField.ContentType.IntegerNumber;
		m_seedField.characterLimit = 11;
		Place((RectTransform)m_seedField.transform, new Vector2(0.5f, 1f), new Vector2(340, -755), new Vector2(240, 60));

		m_previousSeedButton = CreateButton("Previous Seed Button", bg, "", m_bodyFont, 28,
			new Color(0.2f, 0.35f, 0.25f), out m_previousSeedLabel);
		Place((RectTransform)m_previousSeedButton.transform, new Vector2(0.5f, 1f), new Vector2(0, -830), new Vector2(460, 54));
		m_previousSeedButton.onClick.AddListener(OnPreviousSeedClicked);

		var button = CreateButton("Start Button", bg, "Start the party", m_titleFont, 60,
			new Color(0.72f, 0.1f, 0.12f), out _);
		Place((RectTransform)button.transform, new Vector2(0.5f, 1f), new Vector2(0, -905), new Vector2(460, 90));
		button.onClick.AddListener(OnStartClicked);

		m_errorText = CreateText("Error", bg, "", m_bodyFont, 30, new Color(1f, 0.45f, 0.45f));
		Place(m_errorText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -1010), new Vector2(1400, 50));
	}

	private static void AddOutline(GameObject go, Color color)
	{
		var outline = go.AddComponent<Outline>();
		outline.effectColor = color;
		outline.effectDistance = OutlineSize;
		outline.useGraphicAlpha = false;
	}

	private static RectTransform CreateRect(string name, Transform parent)
	{
		var go = new GameObject(name, typeof(RectTransform));
		go.transform.SetParent(parent, false);
		return (RectTransform)go.transform;
	}

	private static void Stretch(RectTransform rt)
	{
		rt.anchorMin = Vector2.zero;
		rt.anchorMax = Vector2.one;
		rt.offsetMin = Vector2.zero;
		rt.offsetMax = Vector2.zero;
	}

	// anchor + pivot at 'anchor', positioned by offset from it
	private static void Place(RectTransform rt, Vector2 anchor, Vector2 offset, Vector2 size)
	{
		rt.anchorMin = anchor;
		rt.anchorMax = anchor;
		rt.pivot = anchor;
		rt.anchoredPosition = offset;
		rt.sizeDelta = size;
	}

	private static TextMeshProUGUI CreateText(string name, Transform parent, string text,
		TMP_FontAsset font, float size, Color color)
	{
		var rt = CreateRect(name, parent);
		var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
		if (font != null)
			tmp.font = font;
		tmp.text = text;
		tmp.fontSize = size;
		tmp.color = color;
		tmp.alignment = TextAlignmentOptions.Center;
		tmp.raycastTarget = false;
		return tmp;
	}

	private TMP_InputField CreateInputField(string name, Transform parent, float fontSize, bool multiLine)
	{
		var root = CreateRect(name, parent);
		root.gameObject.SetActive(false); // configure before TMP_InputField's OnEnable runs
		var bg = root.gameObject.AddComponent<Image>();
		bg.color = new Color(1f, 1f, 1f, 0.95f);
		AddOutline(root.gameObject, Color.black);

		var viewport = CreateRect("Text Area", root);
		Stretch(viewport);
		viewport.offsetMin = new Vector2(16, 12);
		viewport.offsetMax = new Vector2(-16, -12);
		viewport.gameObject.AddComponent<RectMask2D>();

		var text = CreateText("Text", viewport, "", m_bodyFont, fontSize, new Color(0.1f, 0.1f, 0.1f));
		Stretch(text.rectTransform);
		text.alignment = multiLine ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Center;
		text.textWrappingMode = TextWrappingModes.NoWrap;

		var field = root.gameObject.AddComponent<TMP_InputField>();
		field.targetGraphic = bg;
		field.textViewport = viewport;
		field.textComponent = text;
		field.fontAsset = m_bodyFont;
		field.pointSize = fontSize;
		field.lineType = multiLine ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.SingleLine;
		field.scrollSensitivity = 20f;

		root.gameObject.SetActive(true);
		return field;
	}

	private static Button CreateButton(string name, Transform parent, string label, TMP_FontAsset font,
		float fontSize, Color color, out TextMeshProUGUI labelText)
	{
		var rt = CreateRect(name, parent);
		var img = rt.gameObject.AddComponent<Image>();
		img.color = color;
		AddOutline(rt.gameObject, Color.white);
		var button = rt.gameObject.AddComponent<Button>();
		button.targetGraphic = img;

		labelText = CreateText("Label", rt, label, font, fontSize, Color.white);
		Stretch(labelText.rectTransform);
		return button;
	}
}
