using UnityEngine;
using UnityEngine.SceneManagement;

public class S_Ending : MonoBehaviour
{
    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            SceneManager.LoadScene("LVL_Menu_Iso");
        }
    }
}
