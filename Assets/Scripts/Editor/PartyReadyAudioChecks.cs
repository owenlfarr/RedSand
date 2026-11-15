#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;
using UnityEditor;
public static class PartyReadyAudioChecks {
 public static void Build(){
  AssetDatabase.Refresh();int count=0;
  foreach(var name in new[]{"eaglaxle-generic-footstep-2-530779","freesound_community-footstep-1-83098"}){
   var clip=Resources.Load<AudioClip>("PlayerMovement/"+name);if(clip==null||clip.channels!=1||clip.length<=0)throw new Exception("Supplied footstep missing/invalid: "+name);count++;
  }
  new NetworkSceneIdentityBuildCheck().OnPreprocessBuild(null);
  File.WriteAllText("Logs/PartyReadyAudioAssets.txt","PASS "+count+" mono movement sound assets and production network scene identities.");
  StartupSceneChecks.ValidateAndBuild();
 }
}
#endif
