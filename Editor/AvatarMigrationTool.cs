using UnityEngine;
using UnityEditor;
using System.Collections.Generic;

public class AvatarMigrationTool : EditorWindow
{
    private GameObject sourceAvatar;
    private GameObject targetAvatar;

    private bool copyAddedObjects = true;
    private bool copyRootScaleAndView = true;
    private bool copyHeadScaleOnly = true;
    private bool syncExistingActiveAndEditorOnly = true;
    private bool copyMaterials = true;
    private bool copyBlendShapes = true;
    private bool copyBlueprintId = true;
    private bool deactivateSource = true;

    [MenuItem("Tools/ワンクリック改変引っ越しツール")]
    public static void ShowWindow()
    {
        var window = GetWindow<AvatarMigrationTool>("ワンクリック改変引っ越しツール");
        window.minSize = new Vector2(380, 520);
    }

    private void OnGUI()
    {
        GUILayout.Space(6);
        GUILayout.Label("ワンクリック改変引っ越しツール", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "1. Hierarchyの「引っ越し元」と「引っ越し先」をセット\n" +
            "2. 下の実行ボタンを押すと、引っ越し元の改変内容を引っ越し先へまとめてコピーします。\n" +
            "※【項目4の補足】同じ階層にある既存オブジェクトは引っ越し元の表示/非表示・EditorOnlyに合わせ、非表示になったものはEditorOnlyにします。ただし、引っ越し元がEditorOnlyでなく引っ越し先がEditorOnlyのものは、どちらも変更せずそのまま維持します。",
            MessageType.Info);

        EditorGUILayout.Space(8);
        EditorGUIUtility.labelWidth = 150f;
        sourceAvatar = (GameObject)EditorGUILayout.ObjectField("引っ越し元 (元のアバター)", sourceAvatar, typeof(GameObject), true);
        targetAvatar = (GameObject)EditorGUILayout.ObjectField("引っ越し先 (新しいアバター)", targetAvatar, typeof(GameObject), true);
        EditorGUIUtility.labelWidth = 0f;

        EditorGUILayout.Space(10);
        GUILayout.Label("引っ越しする項目", EditorStyles.boldLabel);

        copyAddedObjects = DrawRightEdgeToggle("引っ越し元で追加した衣装・小物・ギミックを引っ越し先にコピーする", copyAddedObjects);
        copyRootScaleAndView = DrawRightEdgeToggle("引っ越し元の全体サイズと視点位置（ViewPosition）を引っ越し先に合わせる", copyRootScaleAndView);
        copyHeadScaleOnly = DrawRightEdgeToggle("引っ越し元のHeadボーンのサイズを引っ越し先に合わせる", copyHeadScaleOnly);
        syncExistingActiveAndEditorOnly = DrawRightEdgeToggle("同じ階層の既存オブジェクトの表示/非表示・EditorOnlyを揃え、非表示をEditorOnlyにする", syncExistingActiveAndEditorOnly);
        copyMaterials = DrawRightEdgeToggle("引っ越し元の素体マテリアルを引っ越し先にコピーする", copyMaterials);
        copyBlendShapes = DrawRightEdgeToggle("引っ越し元の素体シェイプキー（表情・体型調整）を引っ越し先にコピーする", copyBlendShapes);
        copyBlueprintId = DrawRightEdgeToggle("引っ越し元のBlueprint IDを引っ越し先に引き継ぐ", copyBlueprintId);
        deactivateSource = DrawRightEdgeToggle("完了後に引っ越し元を非表示にする", deactivateSource);

        EditorGUILayout.Space(14);
        GUI.enabled = sourceAvatar != null && targetAvatar != null && sourceAvatar != targetAvatar;
        if (GUILayout.Button("ワンクリックで引っ越しを実行する", GUILayout.Height(40)))
        {
            if (EditorUtility.DisplayDialog("確認",
                $"「{sourceAvatar.name}」の改変内容を\n「{targetAvatar.name}」へ引っ越しますか？",
                "実行", "キャンセル"))
            {
                Migrate();
            }
        }
        GUI.enabled = true;
    }

    private bool DrawRightEdgeToggle(string label, bool value)
    {
        Rect rowRect = EditorGUILayout.GetControlRect(false, 22f);
        EditorGUI.DrawRect(new Rect(rowRect.x, rowRect.yMax - 1f, rowRect.width, 1f), new Color(0f, 0f, 0f, 0.15f));

        float toggleWidth = 18f;
        Rect labelRect = new Rect(rowRect.x + 4f, rowRect.y, rowRect.width - toggleWidth - 12f, rowRect.height);
        Rect toggleRect = new Rect(rowRect.xMax - toggleWidth - 4f, rowRect.y + 2f, toggleWidth, toggleWidth);

        if (Event.current.type == EventType.MouseDown && rowRect.Contains(Event.current.mousePosition))
        {
            value = !value;
            GUI.changed = true;
            Event.current.Use();
        }

        GUI.Label(labelRect, label, EditorStyles.label);
        return GUI.Toggle(toggleRect, value, GUIContent.none);
    }

    private void Migrate()
    {
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Avatar Migration");

        if (copyRootScaleAndView)
        {
            SyncRootScaleAndAdjustView(sourceAvatar, targetAvatar);
        }

        Dictionary<string, Transform> targetPathMap = new Dictionary<string, Transform>();
        CollectPathMap(targetAvatar.transform, targetAvatar.transform, targetPathMap);

        if (copyMaterials || copyBlendShapes)
        {
            CopyMeshSettings(sourceAvatar.transform, targetAvatar.transform);
        }

        List<GameObject> copiedRoots = new List<GameObject>();
        List<(GameObject src, GameObject dst)> syncedPairs = new List<(GameObject src, GameObject dst)>();

        SyncAndCopyHierarchy(
            sourceAvatar.transform,
            targetAvatar.transform,
            targetPathMap,
            copiedRoots,
            syncedPairs);

        if (copyAddedObjects)
        {
            foreach (var obj in copiedRoots)
            {
                RemapReferences(obj, sourceAvatar.transform, targetAvatar.transform);
            }
        }

        if (syncExistingActiveAndEditorOnly)
        {
            ApplyEditorOnlyToInactive(copiedRoots, syncedPairs);
        }

        if (copyBlueprintId)
        {
            CopyPipelineBlueprintId(sourceAvatar, targetAvatar);
        }

        if (deactivateSource)
        {
            Undo.RecordObject(sourceAvatar, "Deactivate Source Avatar");
            sourceAvatar.SetActive(false);
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorUtility.DisplayDialog("完了", "引っ越しが完了しました！\nPlayモードやGesture Managerで動作確認してください。", "OK");
    }

    private void ApplyEditorOnlyToInactive(List<GameObject> copiedRoots, List<(GameObject src, GameObject dst)> syncedPairs)
    {
        if (copyAddedObjects)
        {
            foreach (GameObject obj in copiedRoots)
            {
                if (obj != null && !obj.activeSelf && !obj.CompareTag("EditorOnly"))
                {
                    Undo.RecordObject(obj, "Set EditorOnly");
                    obj.tag = "EditorOnly";
                }
            }
        }

        foreach (var pair in syncedPairs)
        {
            GameObject srcObj = pair.src;
            GameObject dstObj = pair.dst;
            if (srcObj == null || dstObj == null) continue;

            bool srcIsEditorOnly = srcObj.CompareTag("EditorOnly");
            bool dstIsEditorOnly = dstObj.CompareTag("EditorOnly");

            // コピー元が EditorOnly でなく、コピー先が EditorOnly の場合は両方とも何もしない
            if (!srcIsEditorOnly && dstIsEditorOnly)
            {
                continue;
            }

            if (!dstObj.activeSelf && !dstIsEditorOnly)
            {
                Undo.RecordObject(dstObj, "Set EditorOnly");
                dstObj.tag = "EditorOnly";
            }
        }
    }

    private void SyncRootScaleAndAdjustView(GameObject src, GameObject dst)
    {
        Vector3 oldDstScale = dst.transform.localScale;
        Vector3 newDstScale = src.transform.localScale;

        Undo.RecordObject(dst.transform, "Sync Root Scale");
        dst.transform.localScale = newDstScale;

        Component dstDesc = dst.GetComponent("VRCAvatarDescriptor");
        if (dstDesc != null)
        {
            SerializedObject dstSo = new SerializedObject(dstDesc);
            SerializedProperty dstView = dstSo.FindProperty("ViewPosition");

            if (dstView != null)
            {
                Vector3 ratio = new Vector3(
                    oldDstScale.x != 0 ? newDstScale.x / oldDstScale.x : 1f,
                    oldDstScale.y != 0 ? newDstScale.y / oldDstScale.y : 1f,
                    oldDstScale.z != 0 ? newDstScale.z / oldDstScale.z : 1f
                );

                Vector3 currentView = dstView.vector3Value;
                dstView.vector3Value = new Vector3(
                    currentView.x * ratio.x,
                    currentView.y * ratio.y,
                    currentView.z * ratio.z
                );
                dstSo.ApplyModifiedProperties();
            }
        }
    }

    private void CollectPathMap(Transform root, Transform current, Dictionary<string, Transform> pathMap)
    {
        if (current != root)
        {
            string path = AnimationUtility.CalculateTransformPath(current, root);
            if (!pathMap.ContainsKey(path))
            {
                pathMap.Add(path, current);
            }
        }
        foreach (Transform child in current)
        {
            CollectPathMap(root, child, pathMap);
        }
    }

    private void SyncAndCopyHierarchy(
        Transform srcCurrent,
        Transform dstCurrent,
        Dictionary<string, Transform> targetPathMap,
        List<GameObject> copiedRoots,
        List<(GameObject src, GameObject dst)> syncedPairs)
    {
        foreach (Transform srcChild in srcCurrent)
        {
            string relPath = AnimationUtility.CalculateTransformPath(srcChild, sourceAvatar.transform);

            if (!targetPathMap.TryGetValue(relPath, out Transform dstChild) || dstChild == null)
            {
                if (copyAddedObjects)
                {
                    GameObject clone = Instantiate(srcChild.gameObject, dstCurrent);
                    clone.name = srcChild.name;
                    clone.transform.localPosition = srcChild.localPosition;
                    clone.transform.localRotation = srcChild.localRotation;
                    clone.transform.localScale = srcChild.localScale;
                    Undo.RegisterCreatedObjectUndo(clone, "Copy Added Object");
                    copiedRoots.Add(clone);
                }
            }
            else
            {
                if (copyHeadScaleOnly && IsHeadOrChildOfHead(srcChild))
                {
                    if (dstChild.localScale != srcChild.localScale)
                    {
                        Undo.RecordObject(dstChild, "Sync Head Scale");
                        dstChild.localScale = srcChild.localScale;
                    }
                }

                if (syncExistingActiveAndEditorOnly)
                {
                    SyncActiveAndEditorOnly(srcChild.gameObject, dstChild.gameObject);
                }

                syncedPairs.Add((srcChild.gameObject, dstChild.gameObject));

                SyncAndCopyHierarchy(
                    srcChild,
                    dstChild,
                    targetPathMap,
                    copiedRoots,
                    syncedPairs);
            }
        }
    }

    private void SyncActiveAndEditorOnly(GameObject srcObj, GameObject dstObj)
    {
        bool srcIsEditorOnly = srcObj.CompareTag("EditorOnly");
        bool dstIsEditorOnly = dstObj.CompareTag("EditorOnly");

        // コピー元が EditorOnly でなく、コピー先が EditorOnly の場合は両方とも何もしない
        if (!srcIsEditorOnly && dstIsEditorOnly)
        {
            return;
        }

        if (dstObj.activeSelf != srcObj.activeSelf)
        {
            Undo.RecordObject(dstObj, "Sync Active State");
            dstObj.SetActive(srcObj.activeSelf);
        }

        if (srcIsEditorOnly && !dstIsEditorOnly)
        {
            Undo.RecordObject(dstObj, "Sync EditorOnly Tag");
            dstObj.tag = "EditorOnly";
        }
    }

    private bool IsHeadOrChildOfHead(Transform t)
    {
        Transform curr = t;
        while (curr != null && curr != sourceAvatar.transform)
        {
            if (curr.name == "Head") return true;
            curr = curr.parent;
        }
        return false;
    }

    private void CopyMeshSettings(Transform srcRoot, Transform dstRoot)
    {
        Component[] srcRenderers = srcRoot.GetComponentsInChildren(typeof(SkinnedMeshRenderer), true);
        foreach (Component c in srcRenderers)
        {
            SkinnedMeshRenderer srcSmr = c as SkinnedMeshRenderer;
            if (srcSmr == null) continue;

            string relPath = AnimationUtility.CalculateTransformPath(srcSmr.transform, srcRoot);
            Transform dstTrans = dstRoot.Find(relPath);
            if (dstTrans == null) continue;

            SkinnedMeshRenderer dstSmr = dstTrans.GetComponent<SkinnedMeshRenderer>();
            if (dstSmr == null) continue;

            Undo.RecordObject(dstSmr, "Copy Mesh Settings");

            if (copyMaterials)
            {
                dstSmr.sharedMaterials = srcSmr.sharedMaterials;
            }

            if (copyBlendShapes && srcSmr.sharedMesh != null && dstSmr.sharedMesh != null)
            {
                int count = Mathf.Min(srcSmr.sharedMesh.blendShapeCount, dstSmr.sharedMesh.blendShapeCount);
                for (int i = 0; i < count; i++)
                {
                    string shapeName = srcSmr.sharedMesh.GetBlendShapeName(i);
                    int dstIndex = dstSmr.sharedMesh.GetBlendShapeIndex(shapeName);
                    if (dstIndex >= 0)
                    {
                        dstSmr.SetBlendShapeWeight(dstIndex, srcSmr.GetBlendShapeWeight(i));
                    }
                }
            }
        }
    }

    private void RemapReferences(GameObject copiedObj, Transform srcRoot, Transform dstRoot)
    {
        Component[] components = copiedObj.GetComponentsInChildren(typeof(Component), true);
        foreach (Component comp in components)
        {
            if (comp == null) continue;
            SerializedObject so = new SerializedObject(comp);
            SerializedProperty prop = so.GetIterator();
            bool modified = false;
            while (prop.NextVisible(true))
            {
                if (prop.propertyType == SerializedPropertyType.ObjectReference && prop.objectReferenceValue != null)
                {
                    Transform refTrans = null;
                    if (prop.objectReferenceValue is Transform t) refTrans = t;
                    else if (prop.objectReferenceValue is GameObject go) refTrans = go.transform;
                    else if (prop.objectReferenceValue is Component c) refTrans = c.transform;
                    if (refTrans != null && refTrans.IsChildOf(srcRoot))
                    {
                        string relPath = AnimationUtility.CalculateTransformPath(refTrans, srcRoot);
                        Transform newTarget = string.IsNullOrEmpty(relPath) ? dstRoot : dstRoot.Find(relPath);
                        if (newTarget != null)
                        {
                            if (prop.objectReferenceValue is Transform)
                            {
                                prop.objectReferenceValue = newTarget;
                                modified = true;
                            }
                            else if (prop.objectReferenceValue is GameObject)
                            {
                                prop.objectReferenceValue = newTarget.gameObject;
                                modified = true;
                            }
                            else if (prop.objectReferenceValue is Component oldComp)
                            {
                                Component newComp = newTarget.GetComponent(oldComp.GetType());
                                if (newComp != null)
                                {
                                    prop.objectReferenceValue = newComp;
                                    modified = true;
                                }
                            }
                        }
                    }
                }
            }
            if (modified)
            {
                so.ApplyModifiedProperties();
            }
        }
    }

    private void CopyPipelineBlueprintId(GameObject src, GameObject dst)
    {
        Component srcPm = src.GetComponent("PipelineManager");
        Component dstPm = dst.GetComponent("PipelineManager");
        if (srcPm == null || dstPm == null) return;
        SerializedObject srcSo = new SerializedObject(srcPm);
        SerializedObject dstSo = new SerializedObject(dstPm);
        SerializedProperty srcId = srcSo.FindProperty("blueprintId");
        SerializedProperty dstId = dstSo.FindProperty("blueprintId");
        if (srcId != null && dstId != null)
        {
            dstId.stringValue = srcId.stringValue;
            dstSo.ApplyModifiedProperties();
        }
    }
}