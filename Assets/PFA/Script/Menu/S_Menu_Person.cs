using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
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

    private int dernierNombreDeBoutons;
    private Vector2 dernierCentre;
    private GameObject dernierButtonPrefab;
    private bool derniereAlignementBordsGauches;
    private readonly List<ButtonSettings> dernieresConfigurations = new List<ButtonSettings>();
    private readonly List<RectTransform> rectsBoutons = new List<RectTransform>();
    private readonly List<CanvasGroup> groupesCanvas = new List<CanvasGroup>();
    private readonly List<Vector3> echellesDepartClic = new List<Vector3>();
    private readonly List<float> transparencesDepartClic = new List<float>();
    private bool configurationInitialisee;
    private int indexBoutonSurvole = -1;
    private int indexBoutonSelectionne = -1;
    private float progressionTransitionClic;
    private bool chargementSceneDemarre;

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
                taille = new Vector2(348f, 98.4f),
                rotation = 4f
            },
            new ButtonSettings
            {
                nom = "OPTIONS",
                distance = 262.8f,
                angle = 46.7f,
                taille = new Vector2(294f, 86.4f),
                rotation = 3f
            },
            new ButtonSettings
            {
                nom = "CRÉDITS",
                distance = 206.4f,
                angle = 29.5f,
                taille = new Vector2(240f, 74.4f),
                rotation = 2f
            },
            new ButtonSettings
            {
                nom = "QUITTER",
                distance = 181.2f,
                angle = 7.6f,
                taille = new Vector2(174f, 57.6f),
                rotation = 1f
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
        indexBoutonSurvole = -1;
        indexBoutonSelectionne = -1;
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

            MenuButtonHoverEffect hoverEffect = nouveauBouton.AddComponent<MenuButtonHoverEffect>();

            int indexBouton = rectsBoutons.Count - 1;

            hoverEffect.Initialiser(this, indexBouton);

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

            if (image != null && settings.sprite != null)
            {
                image.sprite = settings.sprite;
            }

            // Texte
            TMP_Text texte = nouveauBouton.GetComponentInChildren<TMP_Text>();

            if (texte != null)
            {
                texte.text = settings.nom;
                texte.alignment = TextAlignmentOptions.Center;
                texte.rectTransform.localRotation = Quaternion.Inverse(rect.localRotation);
            }
        }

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

        float marge = Mathf.Min(bounds.width, bounds.height) * 0.04f;
        float largeurDisponible = Mathf.Max(1f, bounds.width - marge * 2f);
        float hauteurDisponible = Mathf.Max(1f, bounds.height - marge * 2f);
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
        float bordGaucheCanvas = -bounds.width * 0.5f + marge;
        decalage.x = ((bordGaucheCanvas - centre.x) / echelle) - (minX - centre.x);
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

    public void DefinirBoutonSurvole(int index)
    {
        indexBoutonSurvole = index;
    }

    public void EffacerBoutonSurvole(int index)
    {
        if (indexBoutonSurvole == index)
        {
            indexBoutonSurvole = -1;
        }
    }

    private void SelectionnerBouton(int index)
    {
        if (indexBoutonSelectionne >= 0)
        {
            return;
        }

        indexBoutonSelectionne = index;
        indexBoutonSurvole = -1;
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
                float facteurFinal = boutonSelectionne ? agrandissementAuClic : echelleFinaleDesAutres;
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
            if (indexBoutonSurvole >= 0)
            {
                echelleCible = i == indexBoutonSurvole
                    ? agrandissementAuSurvol
                    : reductionDesAutresBoutons;
            }

            Vector3 cible = Vector3.one * echelleCible;
            rect.localScale = Vector3.Lerp(rect.localScale, cible, facteurLissage);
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

        configurationInitialisee = true;
    }
}
