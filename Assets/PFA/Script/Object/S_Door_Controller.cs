using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class S_Door_Controller : MonoBehaviour
{
    [Header("Door Settings")]
    public List<GameObject> buttonDoors = new List<GameObject>();
    public List<GameObject> doors = new List<GameObject>();
    public List<GameObject> lights = new List<GameObject>();
    [SerializeField] private Transform player;
    [SerializeField] private S_Procedural_Robot_Movement robot;

    [Header("Door Animation")]
    [Min(0.01f)] public float playerOpenDistance = 1.2f;
    public float doorLiftHeight = 3f;
    public float doorMoveDuration = 1.5f;
    public float doorOpenDuration = 10f;

    public static S_Door_Controller instance;

    private readonly Dictionary<GameObject, Vector3> closedDoorPositions = new Dictionary<GameObject, Vector3>();
    private readonly Dictionary<GameObject, Coroutine> doorAnimations = new Dictionary<GameObject, Coroutine>();
    private readonly Dictionary<GameObject, Collider> unlockedDoors = new Dictionary<GameObject, Collider>();

    private void OnEnable()
    {
        if (instance == null)
            instance = this;

        foreach (GameObject door in doors)
        {
            if (door != null && door.TryGetComponent(out Collider doorCollider))
                doorCollider.isTrigger = false;
        }

        Collider[] robotColliders = robot != null ? robot.GetComponentsInChildren<Collider>(true) : null;
        int pairCount = Mathf.Min(buttonDoors.Count, doors.Count);
        for (int i = 0; i < pairCount; i++)
        {
            if (buttonDoors[i] != null && buttonDoors[i].TryGetComponent(out S_Button_Door button))
                button.Bind(this, i, robotColliders, doors[i] != null && unlockedDoors.ContainsKey(doors[i]));
        }
    }

    private void OnDisable()
    {
        if (instance == this)
            instance = null;

        StopAllCoroutines();
        foreach (GameObject door in doorAnimations.Keys)
        {
            if (door != null)
                door.transform.position = closedDoorPositions[door];
        }
        doorAnimations.Clear();
    }

    private void Update()
    {
        if (unlockedDoors.Count == 0)
            return;

        if (player == null)
            player = GameObject.FindGameObjectWithTag("Player")?.transform;
        if (player == null)
            return;

        foreach (KeyValuePair<GameObject, Collider> entry in unlockedDoors)
        {
            GameObject door = entry.Key;
            if (door != null && !doorAnimations.ContainsKey(door) && IsPlayerNear(door, entry.Value))
                StartOpening(door, entry.Value);
        }
    }

    public void UnlockDoor(int index)
    {
        if (index < 0 || index >= doors.Count)
            return;

        GameObject door = doors[index];
        if (door == null || !door.TryGetComponent(out Collider doorCollider) || unlockedDoors.ContainsKey(door))
            return;

        closedDoorPositions.Add(door, door.transform.position);
        unlockedDoors.Add(door, doorCollider);
        ChangeLightColor(index, Color.green);
        if (index < buttonDoors.Count && buttonDoors[index] != null &&
            buttonDoors[index].TryGetComponent(out S_Button_Door button))
        {
            button.SetUnlocked(true);
        }
    }

    internal bool IsRobotCollider(Collider other)
    {
        if (robot != null)
            return !other.isTrigger && other.transform.IsChildOf(robot.transform);

        return other.CompareTag("Ally") || other.GetComponentInParent<S_Procedural_Robot_Movement>() != null;
    }

    public void OpenDoor(int index)
    {
        if (index < 0 || index >= doors.Count)
            return;

        GameObject door = doors[index];
        if (door != null && unlockedDoors.TryGetValue(door, out Collider doorCollider) &&
            !doorAnimations.ContainsKey(door) && IsPlayerNear(door, doorCollider))
        {
            StartOpening(door, doorCollider);
        }
    }

    private bool IsPlayerNear(GameObject door, Collider doorCollider)
    {
        if (player == null || !player.gameObject.activeInHierarchy ||
            doorCollider == null || !doorCollider.enabled || !door.activeInHierarchy)
            return false;

        // Teste le seuil à la position fermée, même lorsque le panneau est levé.
        Vector3 point = player.position + door.transform.position - closedDoorPositions[door];
        return (doorCollider.ClosestPoint(point) - point).sqrMagnitude <= playerOpenDistance * playerOpenDistance;
    }

    private void StartOpening(GameObject door, Collider doorCollider)
    {
        doorAnimations.Add(door, StartCoroutine(OpenAndCloseDoor(door, doorCollider)));
    }

    private IEnumerator OpenAndCloseDoor(GameObject door, Collider doorCollider)
    {
        Vector3 closedPosition = closedDoorPositions[door];
        Vector3 openPosition = closedPosition + Vector3.up * doorLiftHeight;

        do
        {
            yield return MoveDoor(door, doorCollider, openPosition, closing: false);
            yield return new WaitForSeconds(doorOpenDuration);
            while (door != null && IsPlayerNear(door, doorCollider))
                yield return null;
            yield return MoveDoor(door, doorCollider, closedPosition, closing: true);
        }
        while (door != null && door.transform.position != closedPosition);

        doorAnimations.Remove(door);
    }

    private IEnumerator MoveDoor(GameObject door, Collider doorCollider, Vector3 target, bool closing)
    {
        if (door == null)
            yield break;

        Vector3 start = door.transform.position;
        float elapsed = 0f;
        while (door != null && elapsed < doorMoveDuration)
        {
            if (closing && IsPlayerNear(door, doorCollider))
                yield break;

            elapsed += Time.deltaTime;
            door.transform.position = Vector3.Lerp(start, target, elapsed / doorMoveDuration);
            yield return null;
        }

        if (door != null)
            door.transform.position = target;
    }

    public void ChangeLightColor(int index, Color color)
    {
        if (index >= 0 && index < lights.Count && lights[index] != null &&
            lights[index].TryGetComponent(out Light doorLight))
        {
            doorLight.color = color;
        }
    }
}
