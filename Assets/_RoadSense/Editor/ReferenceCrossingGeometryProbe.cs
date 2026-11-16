#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
public static class ReferenceCrossingGeometryProbe{public static void Run(){EditorSceneManager.OpenScene("Assets/_RoadSense/Scenes/driving.unity",OpenSceneMode.Single);var start=new Vector3(-129.54f,-.165f,48.018f);var travel=Quaternion.Euler(0,-16.01f,0)*Vector3.forward;var right=Quaternion.Euler(0,-16.01f,0)*Vector3.right;var lines=new System.Collections.Generic.List<string>();for(float d=0;d<=35;d+=5){var p=start+travel*d;for(float side=-8;side<=8;side+=4){var q=p+right*side;var hits=Physics.RaycastAll(q+Vector3.up*100,Vector3.down,200,~0,QueryTriggerInteraction.Ignore).OrderBy(h=>h.distance).Take(5);lines.Add($"distance={d} side={side} p={q}");foreach(var h in hits)lines.Add($"hit={h.collider.name} point={h.point} normal={h.normal} path={h.collider.transform.root.name}");if(!hits.Any())lines.Add("NO COLLIDER");}}Directory.CreateDirectory("Logs/PedestrianCrossing");File.WriteAllLines("Logs/PedestrianCrossing/geometry-probe.txt",lines);}}
#endif
