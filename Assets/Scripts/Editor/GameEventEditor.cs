using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DotGalacticos.Events;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

// GameEvent'in Inspector'ı: yalnızca seçilen başlangıcın ayarlarını gösterir, adım ekletir, eksikleri söyler.
[CustomEditor(typeof(GameEvent))]
public class GameEventEditor : Editor
{
    private readonly BoxBoundsHandle area = new BoxBoundsHandle();

    public override void OnInspectorGUI()
    {
        var gameEvent = (GameEvent)target;
        serializedObject.Update();

        Field("startsWhen", "Ne zaman başlar");
        switch (gameEvent.StartsWhen)
        {
            case EventStart.AreaEntered:
                Field("areaSize", "Alan boyutu");
                Field("otherEvent", "Önce bitmesi gereken event");
                break;
            case EventStart.LookedAt:
                Field("areaSize", "Alan boyutu");
                Field("lookTarget", "Bakılacak şey");
                Field("lookAngle", "Bakış payı (derece)");
                Field("lookTime", "Bakma süresi (sn)");
                Warn(IsEmpty("lookTarget"), "Bakılacak şey seçilmemiş, olay başlamaz.");
                break;
            case EventStart.DoorOpened:
                Field("door", "Kapı");
                Warn(IsEmpty("door"), "Kapı seçilmemiş, olay başlamaz.");
                break;
            case EventStart.EnemiesDead:
                Field("enemies", "Düşmanlar");
                Field("otherEvent", "ya da şu event'in düşmanları");
                Warn(
                    serializedObject.FindProperty("enemies").arraySize == 0 && IsEmpty("otherEvent"),
                    "Düşman ya da event seçilmemiş, olay başlamaz.");
                break;
            case EventStart.AfterEvent:
                Field("otherEvent", "Beklenen event");
                Warn(IsEmpty("otherEvent"), "Event seçilmemiş, olay başlamaz.");
                break;
        }
        Field("startDelay", "Başlama gecikmesi (sn)");
        SerializedProperty repeats = Field("repeats", "Tekrar oynar");
        if (repeats.boolValue)
            Field("cooldown", "Tekrar arası (sn)");
        serializedObject.ApplyModifiedProperties();

        EditorGUILayout.Space();
        DrawSteps(gameEvent);

        if (!Application.isPlaying)
            return;
        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Şimdi oynat"))
                gameEvent.Play();
            if (GUILayout.Button("Yeniden kur"))
                gameEvent.Rearm();
        }
    }

    private SerializedProperty Field(string property, string label)
    {
        SerializedProperty field = serializedObject.FindProperty(property);
        EditorGUILayout.PropertyField(field, new GUIContent(label, field.tooltip), true);
        return field;
    }

    private bool IsEmpty(string property) => serializedObject.FindProperty(property).objectReferenceValue == null;

    private static void Warn(bool isWrong, string message)
    {
        if (isWrong)
            EditorGUILayout.HelpBox(message, MessageType.Warning);
    }

    private static void DrawSteps(GameEvent gameEvent)
    {
        List<EventStep> steps = gameEvent.Steps;
        EditorGUILayout.LabelField("Adımlar (yukarıdan aşağıya oynar)", EditorStyles.boldLabel);
        for (int i = 0; i < steps.Count; i++)
        {
            string wait = steps[i].Delay > 0f ? $"  +{steps[i].Delay:0.##} sn" : "";
            string beside = steps[i].Waits ? "" : "  (sıradakiyle birlikte)";
            if (GUILayout.Button($"{i + 1}. {steps[i].name}{wait}{beside}", EditorStyles.miniButtonLeft))
                Selection.activeGameObject = steps[i].gameObject;
        }
        if (steps.Count == 0)
            EditorGUILayout.HelpBox("Henüz adım yok. Aşağıdan ekle; sırayı Hierarchy'de sürükleyerek değiştir.", MessageType.Info);

        if (!GUILayout.Button("Adım ekle"))
            return;
        var menu = new GenericMenu();
        foreach (Type type in TypeCache.GetTypesDerivedFrom<EventStep>().Where(t => !t.IsAbstract).OrderBy(NameOf))
        {
            Type chosen = type;
            // Eğik çizgi menüde alt menü açar
            menu.AddItem(new GUIContent(NameOf(type).Replace(" / ", ", ")), false, () => AddStep(gameEvent, chosen));
        }
        menu.ShowAsContext();
    }

    private static string NameOf(Type type) => type.GetCustomAttribute<StepNameAttribute>()?.Name ?? type.Name;

    private static void AddStep(GameEvent gameEvent, Type type)
    {
        string title = NameOf(type);
        int bracket = title.IndexOf(" (", StringComparison.Ordinal);
        var step = new GameObject(bracket > 0 ? title.Substring(0, bracket) : title);
        Undo.RegisterCreatedObjectUndo(step, "Adım ekle");
        Undo.SetTransformParent(step.transform, gameEvent.transform, "Adım ekle");
        step.transform.localPosition = Vector3.zero;
        step.transform.localRotation = Quaternion.identity;
        Component component = Undo.AddComponent(step, type);
        if (component is EnemyStep)
        {
            var enemy = new SerializedObject(component);
            enemy.FindProperty("enemyPrefab").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/Enemy.prefab");
            enemy.ApplyModifiedProperties();
        }
        Selection.activeGameObject = step;
    }

    // Alan, sahnede kenarlarından tutulup çekilir
    private void OnSceneGUI()
    {
        var gameEvent = (GameEvent)target;
        if (gameEvent.StartsWhen != EventStart.AreaEntered && gameEvent.StartsWhen != EventStart.LookedAt)
            return;
        using (new Handles.DrawingScope(new Color(1f, 0.75f, 0.1f), Matrix4x4.TRS(gameEvent.transform.position, gameEvent.transform.rotation, Vector3.one)))
        {
            area.center = Vector3.zero;
            area.size = gameEvent.AreaSize;
            EditorGUI.BeginChangeCheck();
            area.DrawHandle();
            if (!EditorGUI.EndChangeCheck())
                return;
            Undo.RecordObjects(new UnityEngine.Object[] { gameEvent, gameEvent.transform }, "Event alanı");
            gameEvent.AreaSize = area.size;
            Vector3 moved = Handles.matrix.MultiplyPoint3x4(area.center);
            // Alan kayınca adımlar yerinde kalsın
            var children = new List<(Transform step, Vector3 position)>();
            foreach (Transform child in gameEvent.transform)
                children.Add((child, child.position));
            foreach ((Transform step, Vector3 _) in children)
                Undo.RecordObject(step, "Event alanı");
            gameEvent.transform.position = moved;
            foreach ((Transform step, Vector3 position) in children)
                step.position = position;
            PrefabUtility.RecordPrefabInstancePropertyModifications(gameEvent);
            PrefabUtility.RecordPrefabInstancePropertyModifications(gameEvent.transform);
        }
    }
}

// Hierarchy'de sağ tık > Sins Event
public static class GameEventMenu
{
    private const string Folder = "Assets/Prefabs/GameEvents/";
    private const string Menu = "GameObject/Sins Event/";

    [MenuItem(Menu + "Boş event", false, 10)]
    private static void Empty(MenuCommand command)
    {
        Place(new GameObject("Event", typeof(GameEvent)), command);
    }

    [MenuItem(Menu + "Odaya girince üstüne atlayan düşman", false, 30)]
    private static void Pounce(MenuCommand command) => Place("Event_UstuneAtlama", command);

    [MenuItem(Menu + "Kapıyı kırıp dalan düşman", false, 31)]
    private static void Burst(MenuCommand command) => Place("Event_KapidanDalma", command);

    [MenuItem(Menu + "Işıklar sönünce pusu", false, 32)]
    private static void Ambush(MenuCommand command) => Place("Event_IsikPususu", command);

    [MenuItem(Menu + "Bakınca devrilen eşya", false, 33)]
    private static void Topple(MenuCommand command) => Place("Event_DevrilenEsya", command);

    [MenuItem(Menu + "Düşmanlar ölünce açılan kapı", false, 34)]
    private static void Clear(MenuCommand command) => Place("Event_TemizlenceKapi", command);

    private static void Place(string prefabName, MenuCommand command)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + prefabName + ".prefab");
        if (prefab == null)
        {
            Debug.LogError($"{Folder}{prefabName}.prefab bulunamadı.");
            return;
        }
        Place((GameObject)PrefabUtility.InstantiatePrefab(prefab), command);
    }

    // Sahne görünümünün ortasına, varsa zeminin üstüne koyar
    private static void Place(GameObject created, MenuCommand command)
    {
        GameObjectUtility.SetParentAndAlign(created, command.context as GameObject);
        SceneView scene = SceneView.lastActiveSceneView;
        if (scene != null)
        {
            Vector3 point = scene.pivot;
            if (Physics.Raycast(point + Vector3.up, Vector3.down, out RaycastHit floor, 20f, ~0, QueryTriggerInteraction.Ignore))
                point = floor.point;
            created.transform.position = point + Vector3.up * 1.25f;
        }
        Undo.RegisterCreatedObjectUndo(created, "Sins Event");
        Selection.activeGameObject = created;
    }
}
