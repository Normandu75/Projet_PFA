using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public class Tutorial_Trigger : MonoBehaviour
{
    [System.Serializable]
    private class Etape
    {
        [Tooltip("Caméra de cadrage dédiée, désactivée au repos.")]
        public CinemachineCamera plan;
        public Transform cibleLampe;
        // Les anciens points caméra restent utilisables comme cibles de lampe.
        [SerializeField, HideInInspector] private Transform cibleCamera;
        public Transform PointLampe => cibleLampe ? cibleLampe : cibleCamera;
        [Min(0)] public int dialogueIndex;
    }

    [SerializeField] private CinemachineBrain brain;
    [SerializeField] private Dialogue dialogue;
    [SerializeField] private Etape[] etapes = new Etape[0];
    [SerializeField] private GameObject[] hud = new GameObject[0];
    [SerializeField, Min(0.01f)] private float dureeLampe = 0.4f;

    private S_Camera_Controller controller;
    private S_Character_Controller personnage;
    private S_Field_Of_View lampe;
    private Transform axeInitial, viseur;
    private CinemachineCamera planActif;
    private bool[] etatHud;
    private bool pouvaitBouger, actif, termine, dialogueLance;

    private void Reset() => GetComponent<BoxCollider>().isTrigger = true;

    private void OnTriggerEnter(Collider other)
    {
        void Verifier(string element, bool ok, string detail)
        {
            string statut = ok ? "OK" : "ERREUR";
            string message = $"[Tuto · {name}] {element} — {statut} — {detail}";
    
            if (ok)
                Debug.Log(message, this);
            else
                Debug.LogWarning(message, this);
        }
    
        if (!isActiveAndEnabled || actif || termine)
            return;
    
        // Identifier le joueur qui entre dans la box.
        controller = S_Camera_Controller.instance;
        if (!controller)
        {
            Verifier("Contrôleur caméra", false, "S_Camera_Controller.instance est null.");
            return;
        }
    
        if (!controller.player)
        {
            Verifier("Joueur", false, "Le champ player du contrôleur caméra est vide.");
            return;
        }
    
        // Ignorer les colliders du décor et des autres personnages.
        if (!other.transform.IsChildOf(controller.player))
            return;
    
        Verifier("Joueur détecté", true,
            $"{controller.player.name} est entré dans la box avec le collider {other.name}.");
    
        bool peutDemarrer = controller.CanStartTutorial;
        Verifier("Autorisation du contrôleur", peutDemarrer,
            $"CanStartTutorial = {peutDemarrer}.");
    
        // Vérifier les références nécessaires au tutoriel.
        lampe = S_Field_Of_View.instance;
    
        bool brainOk = brain && brain.isActiveAndEnabled;
        bool dialogueOk = dialogue != null;
        bool lampeOk = lampe != null;
        int nombreEtapes = etapes?.Length ?? 0;
    
        Verifier("Brain", brainOk,
            !brain ? "Le champ Brain du trigger est vide."
                   : $"{brain.name} | composant activé = {brain.enabled}, " +
                     $"objet actif = {brain.gameObject.activeInHierarchy}.");
    
        Verifier("Dialogue", dialogueOk,
            dialogue ? dialogue.name : "Le champ Dialogue du trigger est vide.");
    
        Verifier("Lampe du joueur", lampeOk,
            lampe ? lampe.name : "S_Field_Of_View.instance est null.");
    
        Verifier("Liste des étapes", nombreEtapes > 0,
            $"{nombreEtapes} étape(s) configurée(s).");
    
        bool configurationValide = brainOk && dialogueOk && lampeOk && nombreEtapes > 0;
    
        // Vérifier chaque étape avant de toucher à la caméra ou au joueur.
        for (int i = 0; i < nombreEtapes; i++)
        {
            Etape e = etapes[i];
            string prefixe = $"Étape {i + 1} (Élément {i})";
    
            if (e == null)
            {
                Verifier(prefixe, false, "L’entrée est vide dans la liste Étapes.");
                configurationValide = false;
                continue;
            }
    
            bool planAssigne = e.plan != null;
            Verifier($"{prefixe} / Plan assigné", planAssigne,
                planAssigne ? e.plan.name : "Le champ Plan est vide.");
    
            if (planAssigne)
            {
                bool objetActif = e.plan.gameObject.activeInHierarchy;
                bool cameraDesactivee = !e.plan.enabled;
    
                Verifier($"{prefixe} / GameObject actif", objetActif,
                    objetActif ? $"{e.plan.name} est actif."
                               : $"Vérifie que {e.plan.name} et ses parents sont actifs.");
    
                Verifier($"{prefixe} / Composant caméra désactivé", cameraDesactivee,
                    cameraDesactivee ? $"{e.plan.name} est prête pour le trigger."
                                     : $"Avant Play, décoche le composant Cinemachine Camera sur {e.plan.name}.");
    
                configurationValide &= objetActif && cameraDesactivee;
            }
            else
            {
                configurationValide = false;
            }
    
            if (dialogueOk)
            {
                bool indexValide = dialogue.CanPlay(e.dialogueIndex);
                Verifier($"{prefixe} / Dialogue", indexValide,
                    $"{dialogue.name} → CanPlay({e.dialogueIndex}) = {indexValide}.");
    
                configurationValide &= indexValide;
            }
        }
    
        if (!peutDemarrer || !configurationValide)
            return;
    
        // Masquer le HUD ne doit désactiver ni le dialogue ni le trigger.
        foreach (GameObject item in hud)
        {
            if (item && (transform.IsChildOf(item.transform) ||
                         dialogue.transform.IsChildOf(item.transform)))
            {
                Verifier("HUD", false,
                    $"{item.name} contient le trigger ou le dialogue. Retire cet objet de la liste Hud.");
                return;
            }
        }
    
        // Tout est prêt : mémoriser les états avant de lancer la séquence.
        actif = true;
        controller.TutorialActive = true;
    
        personnage = S_Character_Controller.instance;
        if (personnage)
        {
            pouvaitBouger = personnage.canMove;
            personnage.canMove = false;
        }
    
        axeInitial = lampe.viewDirection;
        viseur = new GameObject("Direction lampe tutoriel").transform;
        viseur.SetPositionAndRotation(lampe.ViewOrigin, Axe.rotation);
        lampe.viewDirection = viseur;
    
        etatHud = new bool[hud.Length];
        for (int i = 0; i < hud.Length; i++)
            etatHud[i] = hud[i] && hud[i].activeSelf;
    
        for (int i = 0; i < hud.Length; i++)
        {
            if (hud[i])
                hud[i].SetActive(false);
        }
    
        Verifier("Démarrage du tutoriel", true, $"Premier plan : {etapes[0].plan.name}.");
        StartCoroutine(Sequence());
    }

    private Transform Axe => axeInitial ? axeInitial : lampe.transform;

    private IEnumerator Sequence()
    {
        int lues = 0;
        foreach (Etape e in etapes)
        {
            if (!e.plan) break;
            if (planActif != e.plan)
            {
                if (planActif) planActif.enabled = false;
                planActif = e.plan;
                planActif.enabled = true;
                yield return AttendreTransition();
            }
            if (!brain || brain.ActiveVirtualCamera != e.plan)
            {
                Debug.LogWarning("Le Brain ne sélectionne pas ce plan. Vérifie sa priorité et son canal.", this);
                break;
            }

            yield return OrienterLampe(e.PointLampe);
            if (!dialogue || !dialogue.TryPlay(e.dialogueIndex)) break;
            dialogueLance = true;
            while (dialogue && dialogue.IsPlaying)
            {
                if (lampe) viseur.SetPositionAndRotation(lampe.ViewOrigin, Orientation(e.PointLampe));
                yield return null;
            }
            dialogueLance = false;
            if (!dialogue) break;
            lues++;
        }
        termine = lues == etapes.Length;
        if (planActif) planActif.enabled = false;
        planActif = null;
        yield return OrienterLampe(null);
        yield return AttendreTransition();
        Restaurer();
    }

    private IEnumerator AttendreTransition()
    {
        // Laisse le Brain sélectionner la caméra lors de sa prochaine mise à jour.
        yield return null;
        yield return new WaitForEndOfFrame();
        while (brain && brain.isActiveAndEnabled && brain.IsBlending) yield return null;
    }

    private Quaternion Orientation(Transform point)
    {
        if (!point) return Axe.rotation;
        Vector3 direction = point.position - lampe.ViewOrigin;
        return direction.sqrMagnitude < 0.000001f ? Axe.rotation :
            Quaternion.FromToRotation(Axe.forward, direction.normalized) * Axe.rotation;
    }

    private IEnumerator OrienterLampe(Transform point)
    {
        Quaternion depart = viseur.rotation;
        float duree = Mathf.Max(0.01f, dureeLampe);
        for (float temps = 0; lampe; temps += Time.unscaledDeltaTime)
        {
            float t = Mathf.SmoothStep(0f, 1f, temps / duree);
            viseur.SetPositionAndRotation(lampe.ViewOrigin, Quaternion.Slerp(depart, Orientation(point), t));
            if (temps >= duree) yield break;
            yield return null;
        }
    }

    private void OnDisable()
    {
        if (!actif) return;
        StopAllCoroutines();
        Restaurer();
    }

    private void Restaurer()
    {
        actif = false;
        if (planActif) planActif.enabled = false;
        planActif = null;
        if (dialogueLance && dialogue) dialogue.Close();
        dialogueLance = false;
        if (lampe) lampe.viewDirection = axeInitial;
        if (viseur) Destroy(viseur.gameObject);
        if (controller)
        {
            if (controller.TutorialComposer)
                controller.ResumeGameplayZoom(controller.TutorialComposer.CameraDistance);
            controller.TutorialActive = false;
        }
        if (personnage) personnage.canMove = pouvaitBouger;
        for (int i = 0; i < hud.Length; i++)
            if (hud[i]) hud[i].SetActive(etatHud[i]);
    }
}