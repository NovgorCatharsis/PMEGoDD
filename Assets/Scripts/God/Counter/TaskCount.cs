using TMPro;
using UnityEngine;

public class TaskCount : MonoBehaviour
{
    private EldritchGod _eldritchGod;
    private TextMeshPro _textMesh;

    private void Awake()
    {
        _eldritchGod = GetComponentInParent<EldritchGod>();
        _textMesh = GetComponent<TextMeshPro>();
    }

    private void OnEnable()
    {
        _eldritchGod.TaskChanged += UpdateText;
    }

    private void UpdateText(GodTask task)
    {
        if (gameObject.name == "TaskCount")
        {
            _textMesh.text = task.Done + "/" + task.Required;
        }
        else
        {
            _textMesh.text = "(" + task.Professions + ")";
        }

    }
}