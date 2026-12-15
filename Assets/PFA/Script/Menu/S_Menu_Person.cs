using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

public class PersonaMenuGenerator : MonoBehaviour
{
    [System.Serializable]
    public class ButtonSettings
    {
        public string nom;

        [Header("Position")]
        public float distance = 300f;
        public float angle = 0f;

        [Header("Taille")]
        public Vector2 taille = new Vector2(250f, 100f);

        [Header("Rotation")]
        public float rotation = 0f;

        [Header("Forme")]
        public Sprite sprite;
    }

    [Header("Prefab du bouton")]
    public GameObject buttonPrefab;

    [Header("Nombre de boutons")]
    public int nombreDeBoutons = 5;

    [Header("Centre du menu")]
    public Vector2 centre = Vector2.zero;

    [Header("Position X des boutons (Canvas World Space)")]
    public float positionXBoutonsWorldSpace = -300f;

    [Header("Alignement")]
    public bool alignerBordsGauches;

    [Header("Effet au survol")]
    [Range(1f, 1.5f)] public float agrandissementAuSurvol = 1.12f;
    [Range(0.5f, 1f)] public float reductionDesAutresBoutons = 0.88f;
    [Min(0.1f)] public float vitesseAnimationSurvol = 12f;

    [Header("Transition au clic")]
    [Range(1f, 2f)] public float agrandissementAuClic = 1.35f;
    [Range(0f, 0.5f)] public float echelleFinaleDesAutres = 0.03f;
    [Min(0.1f)] public float dureeTransitionClic = 0.25f;

    [Header("Paramètres des boutons")]
    public List<ButtonSettings> boutons = new List<ButtonSettings>();

    [Header("Images des boutons")]
    [Tooltip("Élément 0 : JOUER, 1 : OPTIONS, 2 : CRÉDITS, 3 : QUITTER.")]
    public List<Sprite> imagesBoutons = new List<Sprite> { null, null, null, null };

    [Header("Polices des boutons")]
    [Tooltip("Élément 0 : JOUER, 1 : OPTIONS, 2 : CRÉDITS, 3 : QUITTER.")]
    public List<TMP_FontAsset> policesBoutons = new List<TMP_FontAsset> { null, null, null, null };

    [Header("Feedback des boutons indisponibles")]
    [SerializeField] private Color couleurBoutonIndisponible = new Color(1f, 0.18f, 0.18f, 1f);
    [SerializeField] private Color couleurBoutonDisponible = new Color(0.18f, 1f, 0.18f, 1f);
    [SerializeField, Min(0.05f)] private float dureeFeedbackIndisponible = 0.35f;
    [SerializeField, Min(0f)] private float amplitudeVibrationBouton = 8f;

    [Header("Orientation manette")]
    [Tooltip("L'objet tourne uniquement autour de son axe local X.")]
    [SerializeField] private GameObject objetAOrienterManette;

    private int dernierNombreDeBoutons;
    private Vector2 dernierCentre;
    private GameObject dernierButtonPrefab;
    private bool derniereAlignementBordsGauches;
    private readonly List<ButtonSettings> dernieresConfigurations = new List<ButtonSettings>();
    private readonly List<Sprite> dernieresImagesBoutons = new List<Sprite>();
    private readonly List<TMP_FontAsset> dernieresPolicesBoutons = new List<TMP_FontAsset>();
    private readonly List<RectTransform> rectsBoutons = new List<RectTransform>();
    private readonly List<CanvasGroup> groupesCanvas = new List<CanvasGroup>();
    private readonly List<Vector3> echellesDepartClic = new List<Vector3>();
    private readonly List<float> transparencesDepartClic = new List<float>();
    private bool configurationInitialisee;
    private int indexBoutonManette = -1;
    private int indexBoutonSelectionne = -1;
    private float prochaineNavigationManette;
    private float progressionTransitionClic;
    private bool chargementSceneDemarre;
    private bool feedbackActionEnCours;
    private S_Mouse_IK suiviTeteMenu;

    [ContextMenu("Appliquer le menu principal (4 boutons)")]
    private void AppliquerDispositionMenuPrincipal()
    {
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(this, "Appliquer le menu principal");
#endif

        nombreDeBoutons = 4;
        alignerBordsGauches = true;
        boutons = new List<ButtonSettings>
        {
            new ButtonSettings
            {
                nom = "JOUER",
                distance = 355.2f,
                angle = 59.5f,
                taille = new Vector2(240f, 74.4f),
                rotation = 0f
            },
            new ButtonSettings
            {
                nom = "OPTIONS",
                distance = 262.8f,
                angle = 53.7826f,
                taille = new Vector2(240f, 74.4f),
                rotation = 0f
            },
            new ButtonSettings
            {
                nom = "CRÉDITS",
                distance = 206.4f,
                angle = 34.867f,
                taille = new Vector2(240f, 74.4f),
                rotation = 0f
            },
            new ButtonSettings
            {
                nom = "QUITTER",
                distance = 181.2f,
                angle = 7.6f,
                taille = new Vector2(240f, 74.4f),
                rotation = 0f
            }
        };

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }

    private void Start()
    {
        GenererMenu();
    }

    private void Update()
    {
        if (ConfigurationModifiee())
        {
            GenererMenu();
        }

        GererNavigationManette();
        AnimerBoutons();
    }

    public void GenererMenu()
    {
        if (buttonPrefab == null)
        {
            Debug.LogError("Le prefab du bouton n'est pas assigné.", this);
            MemoriserConfiguration();
            return;
        }

        Canvas canvas = GetComponentInParent<Canvas>();
        bool canvasWorldSpace = canvas != null && canvas.renderMode == RenderMode.WorldSpace;
        RectTransform canvasRect = null;
        if (canvasWorldSpace)
        {
            canvasRect = canvas.GetComponent<RectTransform>();
            if (canvasRect == null)
            {
                Debug.LogError("Le Canvas World Space doit avoir un RectTransform.", canvas);
                MemoriserConfiguration();
                return;
            }

            Vector3 echelleCanvas = canvasRect.localScale;
            if (Mathf.Abs(echelleCanvas.x) < 0.00001f
                || Mathf.Abs(echelleCanvas.y) < 0.00001f
                || Mathf.Abs(echelleCanvas.z) < 0.00001f)
            {
                canvasRect.localScale = Vector3.one * 0.001f;
            }

            if (canvasRect.rect.width <= 1f || canvasRect.rect.height <= 1f)
            {
                CanvasScaler canvasScaler = canvas.GetComponent<CanvasScaler>();
                canvasRect.sizeDelta = canvasScaler != null
                    ? canvasScaler.referenceResolution
                    : new Vector2(800f, 600f);
            }

            if (!ConfigurerCameraCanvasWorldSpace(canvas))
            {
                MemoriserConfiguration();
                return;
            }
        }

        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Destroy(transform.GetChild(i).gameObject);
        }


        rectsBoutons.Clear();
        groupesCanvas.Clear();
        echellesDepartClic.Clear();
        transparencesDepartClic.Clear();
        indexBoutonManette = rectsBoutons.Count > 0 ? 0 : -1;
        indexBoutonSelectionne = -1;
        prochaineNavigationManette = 0f;
        progressionTransitionClic = 0f;
        chargementSceneDemarre = false;

        int nombreDeConfigurations = boutons == null ? 0 : boutons.Count;

        float bordGaucheCommun = 0f;

        if (alignerBordsGauches && nombreDeConfigurations > 0 && boutons[0] != null)
        {
            ButtonSettings premier = boutons[0];
            float anglePremier = premier.angle * Mathf.Deg2Rad;
            float rotationPremiere = premier.rotation * Mathf.Deg2Rad;
            float demiLargeurTournee = 0.5f * (
                Mathf.Abs(Mathf.Cos(rotationPremiere)) * premier.taille.x
                + Mathf.Abs(Mathf.Sin(rotationPremiere)) * premier.taille.y);
            bordGaucheCommun = Mathf.Cos(anglePremier) * premier.distance - demiLargeurTournee;
        }

        float echelleDisposition = 1f;
        Vector2 decalageDisposition = Vector2.zero;
        if (canvasWorldSpace)
        {
            if (canvasRect.rect.width <= 1f || canvasRect.rect.height <= 1f)
            {
                Debug.LogError("Le Canvas World Space n'a pas de taille exploitable.", canvas);
                MemoriserConfiguration();
                return;
            }

            CalculerAjustementWorldSpace(
                canvasRect.rect,
                bordGaucheCommun,
                positionXBoutonsWorldSpace,
                out echelleDisposition,
                out decalageDisposition);

            if (transform != canvasRect.transform)
            {
                transform.SetPositionAndRotation(
                    canvasRect.TransformPoint(canvasRect.rect.center),
                    canvasRect.rotation);
            }
        }

        for (int i = 0; i < nombreDeBoutons && i < nombreDeConfigurations; i++)
        {
            if (boutons[i] == null)
            {
                continue;
            }

            GameObject nouveauBouton = Instantiate(buttonPrefab, transform);
            
            RectTransform rect = nouveauBouton.GetComponent<RectTransform>();

            ButtonSettings settings = boutons[i];

            Vector2 position = CalculerPositionBouton(settings, bordGaucheCommun);
            rect.anchoredPosition = canvasWorldSpace
                ? centre + ((position - centre + decalageDisposition) * echelleDisposition)
                : position;
            rect.sizeDelta = settings.taille * echelleDisposition;

            rect.localRotation = Quaternion.Euler(0, 0, settings.rotation);

            rectsBoutons.Add(rect);
            int indexBouton = rectsBoutons.Count - 1;

            Graphic[] graphiques = nouveauBouton.GetComponentsInChildren<Graphic>(true);
            foreach (Graphic graphique in graphiques)
            {
                graphique.raycastTarget = false;
            }

            CanvasGroup groupeCanvas = nouveauBouton.GetComponent<CanvasGroup>();
            if (groupeCanvas == null)
            {
                groupeCanvas = nouveauBouton.AddComponent<CanvasGroup>();
            }

            groupesCanvas.Add(groupeCanvas);

            Button composantBouton = nouveauBouton.GetComponent<Button>();

            if (composantBouton != null)
            {
                composantBouton.onClick.AddListener(() => SelectionnerBouton(indexBouton));
            }

            nouveauBouton.name = settings.nom;

            Image image = nouveauBouton.GetComponent<Image>();

            Sprite spriteBouton = settings.sprite;
            if (imagesBoutons != null && i < imagesBoutons.Count && imagesBoutons[i] != null)
            {
                spriteBouton = imagesBoutons[i];
            }

            if (image != null && spriteBouton != null)
            {
                image.sprite = spriteBouton;
            }

            // Texte
            TMP_Text texte = nouveauBouton.GetComponentInChildren<TMP_Text>();

            if (texte != null)
            {
                texte.text = settings.nom;
                texte.color = Color.white;
                if (policesBoutons != null
                    && i < policesBoutons.Count
                    && policesBoutons[i] != null)
                {
                    texte.font = policesBoutons[i];
                }

                texte.alignment = TextAlignmentOptions.Center;
                texte.rectTransform.localRotation = Quaternion.Inverse(rect.localRotation);
            }
        }

        indexBoutonManette = rectsBoutons.Count > 0 ? 0 : -1;
        for (int i = 0; i < rectsBoutons.Count; i++)
        {
            RectTransform rect = rectsBoutons[i];
            if (rect != null)
            {
                rect.localScale = Vector3.one * (i == indexBoutonManette
                    ? agrandissementAuSurvol
                    : reductionDesAutresBoutons);
            }

            CanvasGroup groupeCanvas = i < groupesCanvas.Count ? groupesCanvas[i] : null;
            if (groupeCanvas != null)
            {
                groupeCanvas.alpha = i == indexBoutonManette ? 1f : 0f;
            }
        }

        OrienterTeteVersBoutonManette();
        OrienterObjetVersBoutonManette();
        MemoriserConfiguration();
    }

    private bool ConfigurerCameraCanvasWorldSpace(Canvas canvas)
    {
        Camera cameraMenu = canvas.worldCamera != null ? canvas.worldCamera : Camera.main;
        if (cameraMenu == null)
        {
            Debug.LogError("Aucune caméra n'est assignée au Canvas World Space.", canvas);
            return false;
        }

        canvas.worldCamera = cameraMenu;
        return true;
    }

    private void CalculerAjustementWorldSpace(
        Rect bounds,
        float bordGaucheCommun,
        float positionXBoutonsWorldSpace,
        out float echelle,
        out Vector2 decalage)
    {
        echelle = 1f;
        decalage = Vector2.zero;

        float minX = float.PositiveInfinity;
        float maxX = float.NegativeInfinity;
        float minY = float.PositiveInfinity;
        float maxY = float.NegativeInfinity;
        float facteurAnimation = Mathf.Max(1f, agrandissementAuSurvol, agrandissementAuClic);
        int nombreDeConfigurations = boutons == null ? 0 : boutons.Count;

        for (int i = 0; i < nombreDeBoutons && i < nombreDeConfigurations; i++)
        {
            ButtonSettings settings = boutons[i];
            if (settings == null)
            {
                continue;
            }

            Vector2 position = CalculerPositionBouton(settings, bordGaucheCommun);
            float rotationRad = settings.rotation * Mathf.Deg2Rad;
            float demiLargeur = facteurAnimation * 0.5f * (
                Mathf.Abs(Mathf.Cos(rotationRad)) * settings.taille.x
                + Mathf.Abs(Mathf.Sin(rotationRad)) * settings.taille.y);
            float demiHauteur = facteurAnimation * 0.5f * (
                Mathf.Abs(Mathf.Sin(rotationRad)) * settings.taille.x
                + Mathf.Abs(Mathf.Cos(rotationRad)) * settings.taille.y);

            minX = Mathf.Min(minX, position.x - demiLargeur);
            maxX = Mathf.Max(maxX, position.x + demiLargeur);
            minY = Mathf.Min(minY, position.y - demiHauteur);
            maxY = Mathf.Max(maxY, position.y + demiHauteur);
        }

        if (float.IsInfinity(minX))
        {
            return;
        }

        float margeHorizontale = Mathf.Min(bounds.width, bounds.height) * 0.02f;
        float margeVerticale = Mathf.Min(bounds.width, bounds.height) * 0.04f;
        float largeurDisponible = Mathf.Max(1f, bounds.width - margeHorizontale * 2f);
        float hauteurDisponible = Mathf.Max(1f, bounds.height - margeVerticale * 2f);
        float largeurContenu = maxX - minX;
        float hauteurContenu = maxY - minY;

        if (largeurContenu > 0f)
        {
            echelle = Mathf.Min(echelle, largeurDisponible / largeurContenu);
        }

        if (hauteurContenu > 0f)
        {
            echelle = Mathf.Min(echelle, hauteurDisponible / hauteurContenu);
        }

        echelle = Mathf.Clamp01(echelle);
        float positionXReference = centre.x;
        for (int i = 0; i < nombreDeBoutons && i < nombreDeConfigurations; i++)
        {
            if (boutons[i] != null)
            {
                positionXReference = CalculerPositionBouton(boutons[i], bordGaucheCommun).x;
                break;
            }
        }

        decalage.x = ((positionXBoutonsWorldSpace - centre.x) / echelle)
            - (positionXReference - centre.x);
        decalage.y = centre.y - (minY + maxY) * 0.5f;
    }

    private Vector2 CalculerPositionBouton(ButtonSettings settings, float bordGaucheCommun)
    {
        float angleRad = settings.angle * Mathf.Deg2Rad;
        float x = Mathf.Cos(angleRad) * settings.distance;
        float y = Mathf.Sin(angleRad) * settings.distance;

        if (alignerBordsGauches)
        {
            float rotationRad = settings.rotation * Mathf.Deg2Rad;
            float demiLargeurTournee = 0.5f * (
                Mathf.Abs(Mathf.Cos(rotationRad)) * settings.taille.x
                + Mathf.Abs(Mathf.Sin(rotationRad)) * settings.taille.y);
            x = bordGaucheCommun + demiLargeurTournee;
        }

        return centre + new Vector2(x, y);
    }

    private void SelectionnerBouton(int index)
    {
        if (index < 0 || index >= rectsBoutons.Count)
        {
            return;
        }

        string nomBouton = rectsBoutons[index].gameObject.name;
        if (nomBouton == "OPTIONS" || nomBouton == "CRÉDITS")
        {
            StartCoroutine(FeedbackBoutonIndisponible(index));
            return;
        }

        if (nomBouton == "JOUER" || nomBouton == "QUITTER")
        {
            if (feedbackActionEnCours || indexBoutonSelectionne >= 0)
            {
                return;
            }

            StartCoroutine(FeedbackBoutonDisponible(index));
            return;
        }

        if (indexBoutonSelectionne >= 0)
        {
            return;
        }

        indexBoutonSelectionne = index;
        progressionTransitionClic = 0f;
        echellesDepartClic.Clear();
        transparencesDepartClic.Clear();

        for (int i = 0; i < rectsBoutons.Count; i++)
        {
            echellesDepartClic.Add(rectsBoutons[i] != null ? rectsBoutons[i].localScale : Vector3.one);

            transparencesDepartClic.Add(groupesCanvas[i] != null ? groupesCanvas[i].alpha : 1f);
            
            if (groupesCanvas[i] != null)
            {
                groupesCanvas[i].blocksRaycasts = false;
            }
        }

    }

    private IEnumerator FeedbackBoutonIndisponible(int index)
    {
        if (index < 0 || index >= rectsBoutons.Count)
        {
            yield break;
        }

        yield return FeedbackBouton(index, couleurBoutonIndisponible);
    }

    private IEnumerator FeedbackBoutonDisponible(int index)
    {
        if (index < 0 || index >= rectsBoutons.Count)
        {
            yield break;
        }

        feedbackActionEnCours = true;
        yield return FeedbackBouton(index, couleurBoutonDisponible);

        string nomBouton = rectsBoutons[index].gameObject.name;
        feedbackActionEnCours = false;

        if (nomBouton == "JOUER")
        {
            SelectionnerBoutonApresFeedback(index);
        }
        else if (nomBouton == "QUITTER")
        {
            Application.Quit();
        }
    }

    private IEnumerator FeedbackBouton(int index, Color couleurFeedback)
    {
        RectTransform rect = rectsBoutons[index];
        if (rect == null)
        {
            yield break;
        }

        Image image = rect.GetComponent<Image>();
        TMP_Text texte = rect.GetComponentInChildren<TMP_Text>();
        Color couleurImageInitiale = image != null ? image.color : Color.white;
        Color couleurTexteInitiale = texte != null ? texte.color : Color.white;
        Vector2 positionInitiale = rect.anchoredPosition;

        if (image != null)
        {
            image.color = couleurFeedback;
        }
        if (texte != null)
        {
            texte.color = couleurFeedback;
        }

        VibrerManette(true);
        Handheld.Vibrate();

        float duree = Mathf.Max(0.05f, dureeFeedbackIndisponible);
        float tempsEcoule = 0f;
        while (tempsEcoule < duree)
        {
            tempsEcoule += Time.unscaledDeltaTime;
            float attenuation = 1f - Mathf.Clamp01(tempsEcoule / duree);
            float oscillation = Mathf.Sin(tempsEcoule * 70f);
            rect.anchoredPosition = positionInitiale
                + new Vector2(oscillation * amplitudeVibrationBouton * attenuation, 0f);
            yield return null;
        }

        rect.anchoredPosition = positionInitiale;
        VibrerManette(false);

        if (image != null)
        {
            image.color = couleurImageInitiale;
        }
        if (texte != null)
        {
            texte.color = couleurTexteInitiale;
        }
    }

    private void SelectionnerBoutonApresFeedback(int index)
    {
        if (indexBoutonSelectionne >= 0)
        {
            return;
        }

        indexBoutonSelectionne = index;
        progressionTransitionClic = 0f;
        echellesDepartClic.Clear();
        transparencesDepartClic.Clear();

        for (int i = 0; i < rectsBoutons.Count; i++)
        {
            echellesDepartClic.Add(rectsBoutons[i] != null ? rectsBoutons[i].localScale : Vector3.one);
            transparencesDepartClic.Add(groupesCanvas[i] != null ? groupesCanvas[i].alpha : 1f);

            if (groupesCanvas[i] != null)
            {
                groupesCanvas[i].blocksRaycasts = false;
            }
        }
    }

    private void VibrerManette(bool vibrer)
    {
        Gamepad manette = Gamepad.current;
        if (manette == null)
        {
            return;
        }

        if (vibrer)
        {
            manette.SetMotorSpeeds(0.35f, 0.8f);
        }
        else
        {
            manette.SetMotorSpeeds(0f, 0f);
        }
    }

    private void GererNavigationManette()
    {
        if (indexBoutonSelectionne >= 0 || rectsBoutons.Count == 0)
        {
            return;
        }

        Gamepad manette = Gamepad.current;
        if (manette == null)
        {
            return;
        }

        float directionJoystick = manette.leftStick.ReadValue().y;
        float directionVerticale = directionJoystick;
        bool navigationJoystick = Mathf.Abs(directionJoystick) >= 0.5f;
        if (manette.dpad.up.isPressed)
        {
            directionVerticale = 1f;
            navigationJoystick = false;
        }
        else if (manette.dpad.down.isPressed)
        {
            directionVerticale = -1f;
            navigationJoystick = false;
        }

        if (Mathf.Abs(directionVerticale) >= 0.5f)
        {
            if (Time.unscaledTime >= prochaineNavigationManette)
            {
                if (indexBoutonManette < 0)
                {
                    indexBoutonManette = 0;
                }

                int direction = directionVerticale > 0f ? -1 : 1;
                indexBoutonManette = (indexBoutonManette + direction + rectsBoutons.Count)
                    % rectsBoutons.Count;
                OrienterTeteVersBoutonManette();
                if (navigationJoystick)
                {
                    OrienterObjetVersBoutonManette();
                }

                prochaineNavigationManette = Time.unscaledTime + 0.25f;
            }
        }
        else
        {
            prochaineNavigationManette = 0f;
        }

        if (manette.buttonSouth.wasPressedThisFrame)
        {
            if (indexBoutonManette < 0)
            {
                indexBoutonManette = 0;
                OrienterTeteVersBoutonManette();
            }

            Button bouton = rectsBoutons[indexBoutonManette].GetComponent<Button>();
            if (bouton != null && bouton.IsInteractable())
            {
                bouton.onClick.Invoke();
            }
        }
    }

    private void OrienterTeteVersBoutonManette()
    {
        if (indexBoutonManette < 0 || indexBoutonManette >= rectsBoutons.Count)
        {
            return;
        }

        RectTransform rect = rectsBoutons[indexBoutonManette];
        S_Mouse_IK suivi = ObtenirSuiviTeteMenu();
        if (rect == null || suivi == null)
        {
            return;
        }

        Canvas canvas = GetComponentInParent<Canvas>();
        Camera cameraCanvas = canvas != null && canvas.renderMode == RenderMode.WorldSpace
            ? canvas.worldCamera
            : null;
        Vector2 positionEcran = RectTransformUtility.WorldToScreenPoint(cameraCanvas, rect.position);
        suivi.DefinirCibleManette(positionEcran);
    }

    private void OrienterObjetVersBoutonManette()
    {
        if (objetAOrienterManette == null
            || indexBoutonManette < 0
            || indexBoutonManette >= rectsBoutons.Count)
        {
            return;
        }

        Transform objet = objetAOrienterManette.transform;
        Vector3 axeRotation = objet.right;
        Vector3 direction = rectsBoutons[indexBoutonManette].position - objet.position;
        Vector3 directionDansPlan = Vector3.ProjectOnPlane(direction, axeRotation);
        Vector3 avantDansPlan = Vector3.ProjectOnPlane(objet.forward, axeRotation);

        if (directionDansPlan.sqrMagnitude < 0.0001f
            || avantDansPlan.sqrMagnitude < 0.0001f)
        {
            return;
        }

        float angle = Vector3.SignedAngle(avantDansPlan, directionDansPlan, axeRotation);
        objet.Rotate(Vector3.right, angle, Space.Self);
    }

    private S_Mouse_IK ObtenirSuiviTeteMenu()
    {
        if (suiviTeteMenu == null)
        {
            suiviTeteMenu = FindFirstObjectByType<S_Mouse_IK>();
        }

        return suiviTeteMenu;
    }

    private void AnimerBoutons()
    {
        if (indexBoutonSelectionne >= 0)
        {
            progressionTransitionClic = Mathf.Min(
                2f,
                progressionTransitionClic + Time.unscaledDeltaTime / dureeTransitionClic);
            float transition = Mathf.SmoothStep(0f, 1f, progressionTransitionClic);

            for (int i = 0; i < rectsBoutons.Count; i++)
            {
                RectTransform rect = rectsBoutons[i];
                if (rect == null)
                {
                    continue;
                }

                bool boutonSelectionne = i == indexBoutonSelectionne;
                string nomBoutonSelectionne = rectsBoutons[indexBoutonSelectionne].gameObject.name;
                bool agrandirBoutonSelectionne =
                    boutonSelectionne
                    && nomBoutonSelectionne != "JOUER"
                    && nomBoutonSelectionne != "QUITTER";
                float facteurFinal = agrandirBoutonSelectionne
                    ? agrandissementAuClic
                    : boutonSelectionne ? 1f : echelleFinaleDesAutres;
                rect.localScale = Vector3.Lerp(
                    echellesDepartClic[i],
                    Vector3.one * facteurFinal,
                    transition);

                CanvasGroup groupeCanvas = groupesCanvas[i];
                if (groupeCanvas != null)
                {
                    float alphaFinal = boutonSelectionne ? transparencesDepartClic[i] : 0f;
                    groupeCanvas.alpha = Mathf.Lerp(transparencesDepartClic[i], alphaFinal, transition);
                }
            }

            if (progressionTransitionClic >= 2f
                && !chargementSceneDemarre
                && rectsBoutons[indexBoutonSelectionne].gameObject.name == "JOUER")
            {
                chargementSceneDemarre = true;
                SceneManager.LoadSceneAsync(1);
            }

            return;
        }

        float facteurLissage = 1f - Mathf.Exp(-vitesseAnimationSurvol * Time.unscaledDeltaTime);

        for (int i = 0; i < rectsBoutons.Count; i++)
        {
            RectTransform rect = rectsBoutons[i];
            if (rect == null)
            {
                continue;
            }

            float echelleCible = 1f;
            if (indexBoutonManette >= 0)
            {
                echelleCible = i == indexBoutonManette
                    ? agrandissementAuSurvol
                    : reductionDesAutresBoutons;
            }

            Vector3 cible = Vector3.one * echelleCible;
            rect.localScale = Vector3.Lerp(rect.localScale, cible, facteurLissage);

            CanvasGroup groupeCanvas = groupesCanvas[i];
            if (groupeCanvas != null)
            {
                float alphaCible = indexBoutonManette < 0 || i == indexBoutonManette
                    ? 1f
                    : 0f;
                groupeCanvas.alpha = Mathf.Lerp(groupeCanvas.alpha, alphaCible, facteurLissage);
            }
        }
    }

    private bool ConfigurationModifiee()
    {
        if (!configurationInitialisee
            || dernierNombreDeBoutons != nombreDeBoutons
            || !dernierCentre.Equals(centre)
            || dernierButtonPrefab != buttonPrefab
            || derniereAlignementBordsGauches != alignerBordsGauches)
        {
            return true;
        }

        int nombreDeConfigurations = boutons == null ? 0 : boutons.Count;
        if (dernieresConfigurations.Count != nombreDeConfigurations)
        {
            return true;
        }

        int nombreDImages = imagesBoutons == null ? 0 : imagesBoutons.Count;
        if (dernieresImagesBoutons.Count != nombreDImages)
        {
            return true;
        }

        for (int i = 0; i < nombreDImages; i++)
        {
            if (imagesBoutons[i] != dernieresImagesBoutons[i])
            {
                return true;
            }
        }

        int nombreDePolices = policesBoutons == null ? 0 : policesBoutons.Count;
        if (dernieresPolicesBoutons.Count != nombreDePolices)
        {
            return true;
        }

        for (int i = 0; i < nombreDePolices; i++)
        {
            if (policesBoutons[i] != dernieresPolicesBoutons[i])
            {
                return true;
            }
        }

        for (int i = 0; i < nombreDeConfigurations; i++)
        {
            ButtonSettings actuelle = boutons[i];
            ButtonSettings precedente = dernieresConfigurations[i];

            if (actuelle == null || precedente == null)
            {
                if (actuelle != precedente)
                {
                    return true;
                }

                continue;
            }

            if (actuelle.nom != precedente.nom
                || actuelle.distance != precedente.distance
                || actuelle.angle != precedente.angle
                || !actuelle.taille.Equals(precedente.taille)
                || actuelle.rotation != precedente.rotation
                || actuelle.sprite != precedente.sprite)
            {
                return true;
            }
        }

        return false;
    }

    private void MemoriserConfiguration()
    {
        dernierNombreDeBoutons = nombreDeBoutons;
        dernierCentre = centre;
        dernierButtonPrefab = buttonPrefab;
        derniereAlignementBordsGauches = alignerBordsGauches;
        dernieresConfigurations.Clear();
        dernieresImagesBoutons.Clear();
        dernieresPolicesBoutons.Clear();

        if (boutons != null)
        {
            foreach (ButtonSettings settings in boutons)
            {
                dernieresConfigurations.Add(settings == null ? null : new ButtonSettings
                {
                    nom = settings.nom,
                    distance = settings.distance,
                    angle = settings.angle,
                    taille = settings.taille,
                    rotation = settings.rotation,
                    sprite = settings.sprite
                });
            }
        }

        if (imagesBoutons != null)
        {
            dernieresImagesBoutons.AddRange(imagesBoutons);
        }

        if (policesBoutons != null)
        {
            dernieresPolicesBoutons.AddRange(policesBoutons);
        }

        configurationInitialisee = true;
    }
}
