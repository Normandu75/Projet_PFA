using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public class Tutorial_Trigger : MonoBehaviour
{
    [System.Serializable]
    private class Etape
    {
        public Transform cibleCamera;
        public Transform cibleLampe;
        [Min(0)] public int dialogueIndex;
    }

    [SerializeField] private Dialogue dialogue;
    [SerializeField] private Etape[] etapes = new Etape[0];
    [SerializeField, Min(0.01f)] private float dureeLampe = 0.4f;

    // Conserve les zones déjà configurées tant que leur liste est vide.
    [SerializeField, HideInInspector] private Transform cibleCamera;
    [SerializeField, HideInInspector] private Transform cibleLampe;
    [SerializeField, HideInInspector] private int dialogueIndex;
    [SerializeField] private GameObject[] hud = new GameObject[0];
    [SerializeField, Min(0.01f)] private float dureeAller = 0.8f;
    [SerializeField, Min(0.01f)] private float dureeRetour = 0.65f;
    [SerializeField, Range(0.1f, 1f)] private float facteurZoom = 0.55f;

    private S_Camera_Controller controller;
    private S_Field_Of_View lampe;
    private CinemachinePositionComposer composer;
    // La Follow Camera de cette scène utilise le pipeline historique de Cinemachine.
#pragma warning disable CS0618
    private CinemachineVirtualCamera vcam;
#pragma warning restore CS0618
    private Transform regardInitial, pivotRegard;
    private Transform suiviInitial, axeInitial, pivot, viseur;
    private Vector3 dampingInitial;
    private float distanceInitiale, tailleInitiale;
    private S_Character_Controller personnage;
    private bool pouvaitBouger, actif, termine, dialogueLance;
    private bool[] etatHud;

    private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

    private void OnTriggerEnter(Collider other)
    {
        if (!isActiveAndEnabled || actif || termine) return;
        controller = S_Camera_Controller.instance;
        if (!controller || !controller.CanStartTutorial || !controller.player ||
            !other.transform.IsChildOf(controller.player)) return;

        lampe = S_Field_Of_View.instance;
        composer = controller.TutorialComposer;
#pragma warning disable CS0618
        vcam = composer.GetComponentInParent<CinemachineVirtualCamera>(true);
#pragma warning restore CS0618
        string probleme = null;
        if (!lampe) probleme = "Active S_Field_Of_View sur le joueur.";
        else if (!vcam) probleme = "Le Position Composer doit appartenir à la Cinemachine Virtual Camera du joueur.";
        else if (!vcam.Follow) probleme = "Assigne Follow sur la caméra virtuelle du joueur.";
        else if (!dialogue) probleme = "Assigne Dialogue sur cette zone.";
        var parcours = etapes;
        if ((parcours == null || parcours.Length == 0) && cibleCamera)
            parcours = new[] { new Etape { cibleCamera = cibleCamera, cibleLampe = cibleLampe, dialogueIndex = dialogueIndex } };
        if (probleme == null && (parcours == null || parcours.Length == 0))
            probleme = "Ajoute au moins une étape dans le tutoriel.";
        if (probleme == null)
        {
            for (int i = 0; i < parcours.Length; i++)
            {
                var etape = parcours[i];
                if (etape == null || !etape.cibleCamera)
                    probleme = $"Étape {i + 1} : assigne la cible caméra.";
                else if (!dialogue.CanPlay(etape.dialogueIndex))
                    probleme = $"Étape {i + 1} : dialogue d’index {etape.dialogueIndex} indisponible sur {dialogue.name}.";
                if (probleme != null) break;
            }
        }
        if (probleme != null)
        {
            Debug.LogWarning(probleme, this);
            return;
        }
        foreach (GameObject item in hud)
        {
            if (item && (dialogue.transform.IsChildOf(item.transform) ||
                transform.IsChildOf(item.transform)))
            {
                Debug.LogWarning("Le HUD contient le dialogue ou le trigger.", this);
                return;
            }
        }

        actif = true;
        controller.TutorialActive = true;
        suiviInitial = vcam.Follow;
        regardInitial = vcam.LookAt;
        axeInitial = lampe.viewDirection;
        dampingInitial = composer.Damping;
        distanceInitiale = composer.CameraDistance;
        tailleInitiale = vcam.m_Lens.OrthographicSize;
        personnage = S_Character_Controller.instance;
        if (personnage)
        {
            pouvaitBouger = personnage.canMove;
            personnage.canMove = false;
        }
        etatHud = new bool[hud.Length];
        for (int i = 0; i < hud.Length; i++)
            etatHud[i] = hud[i] && hud[i].activeSelf;
        for (int i = 0; i < hud.Length; i++)
            if (hud[i]) hud[i].SetActive(false);

        pivot = new GameObject("Suivi tutoriel").transform;
        viseur = new GameObject("Direction lampe tutoriel").transform;
        if (regardInitial) pivotRegard = new GameObject("Regard tutoriel").transform;
        PlacerPivot(suiviInitial.position);
        viseur.SetPositionAndRotation(lampe.ViewOrigin, Axe.rotation);
        composer.Damping = Vector3.zero;
        vcam.Follow = pivot;
        if (pivotRegard) vcam.LookAt = pivotRegard;
        lampe.viewDirection = viseur;
        StartCoroutine(Sequence(parcours));
    }

    private Transform Axe => axeInitial ? axeInitial : lampe.transform;

    private IEnumerator Sequence(Etape[] parcours)
    {
        int etapesLues = 0;
        foreach (var etape in parcours)
        {
            yield return DeplacerCamera(etape);
            if (!etape.cibleCamera) break;

            yield return OrienterLampe(etape);
            if (!etape.cibleCamera || !dialogue || !dialogue.TryPlay(etape.dialogueIndex))
            {
                Debug.LogWarning($"Étape {etapesLues + 1} interrompue avant le dialogue.", this);
                break;
            }

            dialogueLance = true;
            while (dialogue && dialogue.IsPlaying && etape.cibleCamera)
            {
                PlacerPivot(etape.cibleCamera.position);
                viseur.SetPositionAndRotation(lampe.ViewOrigin, Orientation(etape));
                yield return null;
            }
            if (dialogue && dialogue.IsPlaying) dialogue.Close();
            dialogueLance = false;
            if (!dialogue || !etape.cibleCamera) break;
            etapesLues++;
        }
        termine = etapesLues == parcours.Length;
        yield return DeplacerCamera(null);
        Restore();
    }

    private Quaternion Orientation(Etape etape)
    {
        Transform point = etape.cibleLampe ? etape.cibleLampe : etape.cibleCamera;
        Vector3 direction = point.position - lampe.ViewOrigin;
        return direction.sqrMagnitude > 0.000001f
            ? Quaternion.FromToRotation(Axe.forward, direction.normalized) * Axe.rotation
            : Axe.rotation;
    }

    private void PlacerPivot(Vector3 position)
    {
        pivot.SetPositionAndRotation(position, suiviInitial.rotation);
        if (pivotRegard && regardInitial)
            pivotRegard.SetPositionAndRotation(regardInitial.position + position - suiviInitial.position,
                regardInitial.rotation);
    }

    private IEnumerator DeplacerCamera(Etape etape)
    {
        bool retour = etape == null;
        Vector3 depart = pivot.position;
        Quaternion directionDepart = viseur.rotation;
        float distanceDepart = composer.CameraDistance;
        float tailleDepart = vcam.m_Lens.OrthographicSize;
        float distanceFin = retour ? controller.NormalTutorialReturnDistance : Mathf.Max(0.1f, distanceInitiale * facteurZoom);
        float tailleFin = retour ? tailleInitiale : tailleInitiale * facteurZoom;
        float duree = Mathf.Max(0.01f, retour ? dureeRetour : dureeAller);
        for (float temps = 0f; ; temps += Time.unscaledDeltaTime)
        {
            Transform cible = retour ? suiviInitial : etape.cibleCamera;
            if (!cible || !suiviInitial || !lampe || !composer || !vcam) yield break;
            float t = Mathf.SmoothStep(0f, 1f, temps / duree);
            PlacerPivot(Vector3.Lerp(depart, cible.position, t));
            composer.CameraDistance = Mathf.Lerp(distanceDepart, distanceFin, t);
            vcam.m_Lens.OrthographicSize = Mathf.Lerp(tailleDepart, tailleFin, t);
            viseur.SetPositionAndRotation(lampe.ViewOrigin,
                retour ? Quaternion.Slerp(directionDepart, Axe.rotation, t) : directionDepart);
            if (temps >= duree) yield break;
            yield return null;
        }
    }

    private IEnumerator OrienterLampe(Etape etape)
    {
        Quaternion depart = viseur.rotation;
        float duree = Mathf.Max(0.01f, dureeLampe);
        for (float temps = 0f; etape.cibleCamera; temps += Time.unscaledDeltaTime)
        {
            float t = Mathf.SmoothStep(0f, 1f, temps / duree);
            PlacerPivot(etape.cibleCamera.position);
            viseur.SetPositionAndRotation(lampe.ViewOrigin, Quaternion.Slerp(depart, Orientation(etape), t));
            if (temps >= duree) yield break;
            yield return null;
        }
    }

    private void OnDisable()
    {
        if (!actif) return;
        StopAllCoroutines();
        Restore();
    }

    private void Restore()
    {
        actif = false;
        if (dialogueLance && dialogue) dialogue.Close();
        dialogueLance = false;
        if (lampe) lampe.viewDirection = axeInitial;
        if (vcam)
        {
            vcam.Follow = suiviInitial;
            if (pivotRegard) vcam.LookAt = regardInitial;
            var lens = vcam.m_Lens;
            lens.OrthographicSize = tailleInitiale;
            vcam.m_Lens = lens;
        }
        if (composer)
        {
            composer.Damping = dampingInitial;
            composer.CameraDistance = controller && termine ? controller.NormalTutorialReturnDistance : distanceInitiale;
        }
        if (controller)
        {
            if (composer) controller.ResumeGameplayZoom(composer.CameraDistance);
            controller.TutorialActive = false;
        }
        if (personnage) personnage.canMove = pouvaitBouger;
        for (int i = 0; i < hud.Length; i++)
            if (hud[i]) hud[i].SetActive(etatHud[i]);
        if (pivotRegard) Destroy(pivotRegard.gameObject);
        if (pivot) Destroy(pivot.gameObject);
        if (viseur) Destroy(viseur.gameObject);
    }
}
