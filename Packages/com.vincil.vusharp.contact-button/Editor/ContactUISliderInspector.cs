using UnityEditor;
using UnityEngine;

namespace Vincil.VUSharp.UI.ContactButton
{
    [CustomEditor(typeof(ContactUISlider), true)]
    public class ContactUISliderInspector : Editor
    {
        private SerializedProperty onValueChangedEventReceiversProperty;
        private SerializedProperty onValueChangedEventReceiverMethodNamesProperty;
        int onValueChangedNewSize = 0;

        private SerializedProperty onPressEventReceiversProperty;
        private SerializedProperty onPressEventReceiverMethodNamesProperty;
        int onPressNewSize = 0;

        private SerializedProperty onReleaseEventReceiversProperty;
        private SerializedProperty onReleaseEventReceiverMethodNamesProperty;
        int onReleaseNewSize = 0;

        private void OnEnable()
        {
            onValueChangedEventReceiversProperty = serializedObject.FindProperty("onValueChangedEventReceiversArray");
            onValueChangedEventReceiverMethodNamesProperty = serializedObject.FindProperty("onValueChangedEventReceiverMethodNamesArray");
            onValueChangedNewSize = onValueChangedEventReceiversProperty.arraySize;

            onPressEventReceiversProperty = serializedObject.FindProperty("onPressEventReceiversArray");
            onPressEventReceiverMethodNamesProperty = serializedObject.FindProperty("onPressEventReceiverMethodNamesArray");
            onPressNewSize = onPressEventReceiversProperty.arraySize;

            onReleaseEventReceiversProperty = serializedObject.FindProperty("onReleaseEventReceiversArray");
            onReleaseEventReceiverMethodNamesProperty = serializedObject.FindProperty("onReleaseEventReceiverMethodNamesArray");
            onReleaseNewSize = onReleaseEventReceiversProperty.arraySize;
        }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            serializedObject.Update();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("OnValueChanged Listeners (UdonBehaviour & Method Names)", EditorStyles.boldLabel);
            HandleParallelArray(onValueChangedEventReceiversProperty, onValueChangedEventReceiverMethodNamesProperty, ref onValueChangedNewSize);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("OnPress Listeners (UdonBehaviour & Method Names)", EditorStyles.boldLabel);
            HandleParallelArray(onPressEventReceiversProperty, onPressEventReceiverMethodNamesProperty, ref onPressNewSize);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("OnRelease Listeners (UdonBehaviour & Method Names)", EditorStyles.boldLabel);
            HandleParallelArray(onReleaseEventReceiversProperty, onReleaseEventReceiverMethodNamesProperty, ref onReleaseNewSize);

            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("Range, direction, whole numbers, fill and handle are set on the Slider component. OnPress and OnRelease fire only for contact (VR touch) input.", MessageType.None);

            serializedObject.ApplyModifiedProperties();
        }

        private void HandleParallelArray(SerializedProperty objectReferenceArrayProperty, SerializedProperty stringArrayProperty, ref int arrayNewSizeProperty)
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Add", GUILayout.Width(100)))
            {
                arrayNewSizeProperty++;
            }
            if (GUILayout.Button("Remove", GUILayout.Width(100)))
            {
                if (arrayNewSizeProperty > 0) arrayNewSizeProperty--;
            }
            EditorGUILayout.EndHorizontal();

            if (arrayNewSizeProperty != objectReferenceArrayProperty.arraySize)
            {
                int arraySizeDifference = arrayNewSizeProperty - objectReferenceArrayProperty.arraySize;
                objectReferenceArrayProperty.arraySize = arrayNewSizeProperty;
                stringArrayProperty.arraySize = arrayNewSizeProperty;
                if (arraySizeDifference > 0)
                {
                    for (int i = objectReferenceArrayProperty.arraySize - arraySizeDifference; i < objectReferenceArrayProperty.arraySize; i++)
                    {
                        objectReferenceArrayProperty.GetArrayElementAtIndex(i).objectReferenceValue = null;
                        stringArrayProperty.GetArrayElementAtIndex(i).stringValue = "";
                    }
                }
            }

            for (int i = 0; i < objectReferenceArrayProperty.arraySize; i++)
            {
                EditorGUILayout.BeginHorizontal();
                SerializedProperty objectReferenceElement = objectReferenceArrayProperty.GetArrayElementAtIndex(i);
                SerializedProperty stringElement = stringArrayProperty.GetArrayElementAtIndex(i);
                EditorGUILayout.PropertyField(objectReferenceElement, GUIContent.none, GUILayout.MinWidth(50));
                EditorGUILayout.PropertyField(stringElement, GUIContent.none, GUILayout.MinWidth(30));
                EditorGUILayout.EndHorizontal();
            }
        }
    }
}
