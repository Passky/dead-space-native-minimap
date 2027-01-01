using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Interfaces;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using Frosty.Core;
using Frosty.Core.Mod;
using Newtonsoft.Json;
class MapLogger : ILogger {
 public void Log(string t,params object[] v){Console.WriteLine(t,v);}
 public void LogWarning(string t,params object[] v){Console.WriteLine("WARNING "+t,v);}
 public void LogError(string t,params object[] v){Console.WriteLine("ERROR "+t,v);}
}
class BuildMap {
 static AssetManager am;
 static string outputDirectory;
 static object New(string t,int id){dynamic o=TypeLibrary.CreateObject(t);o.SetInstanceGuid(new AssetClassGuid(id));return o;}
 static int Hash(string s){uint h=5381;foreach(char c in s)h=h*33^c;return unchecked((int)h);}
 static object Find(EbxAsset a,string t){return a.Objects.First(x=>x.GetType().Name==t);}
 static object ById(EbxAsset a,int id){return a.Objects.First(x=>((AssetClassGuid)((dynamic)x).GetInstanceGuid()).InternalId==id);}
 static object Event(object src,int se,object dst,int te){dynamic c=TypeLibrary.CreateObject("EventConnection");c.Source=new PointerRef(src);c.Target=new PointerRef(dst);dynamic s=TypeLibrary.CreateObject("EventSpec");s.Id=se;c.SourceEvent=s;dynamic t=TypeLibrary.CreateObject("EventSpec");t.Id=te;c.TargetEvent=t;c.TargetType=(dynamic)Enum.Parse(TypeLibrary.GetType("EventConnectionTargetType"),"EventConnectionTargetType_Client");return c;}
 static object Property(object src,int sf,object dst,int tf){dynamic c=TypeLibrary.CreateObject("PropertyConnection");c.Source=new PointerRef(src);c.Target=new PointerRef(dst);c.SourceFieldId=sf;c.TargetFieldId=tf;c.Flags=(uint)2;return c;}
 static object Link(object src,int sf,object dst,int tf){dynamic c=TypeLibrary.CreateObject("LinkConnection");c.Source=new PointerRef(src);c.Target=new PointerRef(dst);c.SourceFieldId=sf;c.TargetFieldId=tf;return c;}
 static void Append(dynamic root,string field,object item){((IList)((object)root).GetType().GetProperty(field).GetValue(root,null)).Add(item);}
 static byte[] SerializeResource(EbxAsset asset,string name,EbxAssetEntry original,Dictionary<object,int> appendedArrayDonors=null){
  byte[] b;
  using(var w=EbxBaseWriter.CreateWriter(new MemoryStream(),EbxWriteFlags.DoNotSort)){
   byte[] source;using(var stream=am.GetAsset(original))using(var mem=new MemoryStream()){stream.CopyTo(mem);source=mem.ToArray();}
   w.WriteAsset(asset,new MemoryStream(source));b=w.ToByteArray();b=HashFix.Repair(source,b,asset,w,appendedArrayDonors);
  }
  File.WriteAllBytes(Path.Combine(outputDirectory,name+".ebx"),b);
  Console.WriteLine("Serialized "+name+": "+b.Length+" bytes");
  return b;
 }
 [STAThread] static void Main(string[] args){try{
  if(args.Length!=2)throw new ArgumentException("Usage: NativeMinimapBuilder.exe <game-directory> <output-directory>");
  string gameDirectory=Path.GetFullPath(args[0]);
  outputDirectory=Path.GetFullPath(args[1]);Directory.CreateDirectory(outputDirectory);
  // Frosty resolves its profiles and plugins relative to the builder executable.
  Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
  AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>e.Name.Split(',')[0]=="EbxClasses"?Assembly.LoadFrom("Profiles/DeadSpaceSDK.dll"):null;
  ProfilesLibrary.Initialize();ProfilesLibrary.SelectProfile(ProfileVersion.DeadSpace);TypeLibrary.Initialize();
  var log=new MapLogger();App.Logger=log;
  var fs=new FileSystemManager(gameDirectory);foreach(var s in ProfilesLibrary.Sources)fs.AddSource(s.Path,s.SubDirs);
  fs.Initialize(new byte[]{11,14,4,3,4,9,8,12,1,7,8,1,14,11,11,2});App.FileSystemManager=fs;
  var rm=new ResourceManager(fs);rm.SetLogger(log);rm.Initialize();App.ResourceManager=rm;
  am=new AssetManager(fs,rm);am.SetLogger(log);am.Initialize(false);TypeLibrary.Reflection.LoadClassInfoAssets(am);App.AssetManager=am;
  App.PluginManager=new PluginManager(log,PluginManagerType.Editor);
  string configPath=Path.Combine(outputDirectory,"build-config.json");
  File.WriteAllText(configPath,"{}");Config.Load(configPath);
  var rig=am.GetEbx("Game/UI/Prefabs/LPF_UI_Menu_Rig");
  var orig=am.GetEbxEntry("Game/UI/Widgets/WGT_Rig_Map");
  var mini=am.GetEbx(orig);dynamic mr=mini.RootObject;
  string miniName="Game/UI/Widgets/WGT_Persistent_Map";
  mini.SetFileGuid(new Guid("b39b27bf-b7c0-4be9-ab91-e1d16bf9704e"));mr.SetInstanceGuid(new AssetClassGuid(new Guid("c58d578b-9b43-4df5-8af8-ad8bfd4bf938"),-1));mr.Name=miniName;
  mr.ClientSchematics=new PointerRef();mr.ServerSchematics=new PointerRef();mr.SchematicsBusFieldOffset=(uint)0;
  mr.EventConnections.Clear();mr.PropertyConnections.Clear();mr.LinkConnections.Clear();
  dynamic widget=Find(mini,"RimeWidgetEntityData");widget.Components.Clear();widget.Layers.Clear();
  dynamic map=Find(mini,"BeyondMapLogicEntityData");map.IsMapVisible=false;map.SnapToPlayerMarker=true;map.SnapToObjectiveMarker=false;
  map.ScaleMultiplier=0.0175f;map.ZoomMultiplier=0.0175f;
  dynamic anchor=map.MapCenterTransform;dynamic position=anchor.trans;position.x=0.001f;position.y=-0.175f;position.z=0.0f;anchor.trans=position;map.MapCenterTransform=anchor;
  // Use the original map controller and its room/floor/marker assets; no replacement renderer.
  widget.Components.Add(new PointerRef((object)map));
  // Native recenter reads the selected-objective output before publishing its new value.
  // Keep its storage bound without feeding the quest-selection UI or changing tracking.
  dynamic selectionStorage=ById(mini,0xc3);
  widget.Components.Add(new PointerRef((object)selectionStorage));
  Append(mr,"PropertyConnections",Property(map,unchecked((int)0x2711aeb7),selectionStorage,Hash("UintValue")));
  dynamic delay=ById(mini,0x177);delay.AutoStart=false;delay.RunOnce=false;delay.Delay=0.25f;
  widget.Components.Add(new PointerRef((object)delay));
  // Poll the player root position, not the camera pose, before deciding to rebuild the route.
  // Identity rotation prevents character turns from invalidating a stationary route.
  dynamic playerProvider=ById(rig,0x33);playerProvider.SetInstanceGuid(new AssetClassGuid(1007));mini.AddObject(playerProvider);
  dynamic playerTransform=New("TransformProvider_Entity",1008);
  playerTransform.Entity=new PointerRef((object)playerProvider);mini.AddObject(playerTransform);
  dynamic identity=New("TransformProvider_Const",1009);mini.AddObject(identity);
  dynamic positionOnly=New("TransformProvider_Mix",1010);
  positionOnly.Rotation=new PointerRef((object)identity);positionOnly.Translation=new PointerRef((object)playerTransform);mini.AddObject(positionOnly);
  dynamic playerSample=New("TransformProviderEntityData",1011);
  playerSample.Flags=(uint)0x02000000;
  playerSample.Provider=new PointerRef((object)positionOnly);
  playerSample.Realm=(dynamic)Enum.Parse(TypeLibrary.GetType("Realm"),"Realm_Client");
  playerSample.TransformSpace=(dynamic)Enum.Parse(TypeLibrary.GetType("TransformProviderEntityTransformSpace"),"TransformProviderEntityTransformSpace_WorldSpace");
  playerSample.UpdateMode=(dynamic)Enum.Parse(TypeLibrary.GetType("ProviderEntityUpdateMode"),"ProviderEntityUpdateMode_UpdateWhenUpdateValueInputIsFired");
  playerSample.InitializeValueOnEntityCreation=false;
  mini.AddObject(playerSample);widget.Components.Add(new PointerRef((object)playerSample));
  // Preserve the native property-input realm so Value is actually connected.
  dynamic playerMoved=ById(rig,0x1e);playerMoved.SetInstanceGuid(new AssetClassGuid(1012));playerMoved.AlwaysSend=false;
  mini.AddObject(playerMoved);widget.Components.Add(new PointerRef((object)playerMoved));
  Append(mr,"EventConnections",Event(delay,Hash("Out"),playerSample,Hash("UpdateValue")));
  Append(mr,"PropertyConnections",Property(playerSample,Hash("Value"),playerMoved,Hash("Value")));
  Append(mr,"EventConnections",Event(playerMoved,Hash("ValueChanged"),map,unchecked((int)0x248e95b8)));
  Append(mr,"EventConnections",Event(delay,Hash("Out"),delay,unchecked((int)0x4db654d2)));
  // Both maps read the game's native tracked quest state and locator route.
  // This observer never writes a selected objective back into quest tracking.
  dynamic tracked=ById(mini,0xfa);dynamic quests=ById(mini,0xf8);
  widget.Components.Add(new PointerRef((object)tracked));widget.Components.Add(new PointerRef((object)quests));
  Append(mr,"PropertyConnections",Property(tracked,Hash("ActiveTrackedQuestType"),map,Hash("LocatorType")));
  Append(mr,"EventConnections",Event(widget,unchecked((int)0xda9d6198),delay,unchecked((int)0x0db4b330)));
  Append(mr,"EventConnections",Event(widget,unchecked((int)0xda9d6198),map,unchecked((int)0x23c54b0c)));
  // Visibility is a current native state, not a latch reset by individual menu exits.
  // Keep this observer alive while hidden so it can see gameplay resume.
  // Native tram-state changes release the old scene before rebuilding its marker parent.
  // Keep that lifecycle input separate from the gameplay visibility channel.
  dynamic tram=ById(mini,0xfe);
  widget.Components.Add(new PointerRef((object)tram));
  Append(mr,"PropertyConnections",Property(tram,Hash("IsInTram"),map,Hash("IsInTram")));
  dynamic flow=New("SchematicChannelEntityData",1013);
  flow.Flags=tram.Flags;flow.Realm=tram.Realm;flow.IsGlobalChannel=tram.IsGlobalChannel;
  flow.Enabled=tram.Enabled;flow.InputPropertiesEnabled=tram.InputPropertiesEnabled;
  mini.AddObject(flow);
  var flowAsset=am.GetEbx("Game/UI/Channels/SC_MenuFlow");
  flow.Channel=new PointerRef(new EbxImportReference{FileGuid=flowAsset.FileGuid,ClassGuid=flowAsset.RootInstanceGuid});
  flow.OutputProperties.Clear();foreach(int index in new[]{0,1,4,5,6,7,8,9})flow.OutputProperties.Add(index);
  dynamic blocked=ById(mini,0x8e);blocked.InputCount=(uint)6;
  dynamic allowed=ById(mini,0x178);allowed.In=false;
  dynamic visible=ById(mini,0x106);visible.InputCount=(uint)3;
  dynamic transition=ById(mini,0x110);transition.Bool=false;transition.TriggerOnStart=true;transition.TriggerOnPropertyChange=true;transition.AlwaysSend=false;
  foreach(object component in new object[]{flow,blocked,allowed,visible,transition})widget.Components.Add(new PointerRef(component));
  int[] blockedFields={unchecked((int)0x19484d9a),unchecked((int)0x5cf61955),unchecked((int)0xded1aa89),unchecked((int)0x8640602b),unchecked((int)0x86cb65b6),unchecked((int)0xbfcc14b2)};
  for(int i=0;i<blockedFields.Length;i++)Append(mr,"PropertyConnections",Property(flow,blockedFields[i],blocked,Hash("In"+(i+1))));
  Append(mr,"PropertyConnections",Property(blocked,Hash("Out"),allowed,Hash("In")));
  Append(mr,"PropertyConnections",Property(flow,unchecked((int)0xa202f1c3),visible,Hash("In1")));
  Append(mr,"PropertyConnections",Property(flow,unchecked((int)0x69ea0a4d),visible,Hash("In2")));
  Append(mr,"PropertyConnections",Property(allowed,Hash("Out"),visible,Hash("In3")));
  // Republish the current visibility to run the native display refresh without reselecting rooms.
  // Reset reads the live DefaultValue binding, so a late sync cannot force a hidden map visible.
  dynamic presentation=ById(rig,0x77);presentation.SetInstanceGuid(new AssetClassGuid(1006));
  presentation.Flags=(uint)presentation.Flags|0x08000000u;
  presentation.In=false;presentation.DefaultValue=false;
  mini.AddObject(presentation);widget.Components.Add(new PointerRef((object)presentation));
  // A route replacement must publish its basis even if the camera has not moved.
  // The display refresh performs both steps without resetting the selected room.
  Append(mr,"EventConnections",Event(quests,unchecked((int)0x5e88c471),presentation,Hash("Reset")));
  Append(mr,"PropertyConnections",Property(visible,Hash("Out"),presentation,Hash("In")));
  Append(mr,"PropertyConnections",Property(visible,Hash("Out"),presentation,Hash("DefaultValue")));
  Append(mr,"PropertyConnections",Property(presentation,Hash("Value"),map,Hash("IsMapVisible")));
  Append(mr,"PropertyConnections",Property(presentation,Hash("Value"),transition,Hash("Bool")));
  // Reuse the Boolean field in place to preserve its native boxed type descriptor.
  dynamic contract=ById(mini,0x166);dynamic visibilityField=contract.Fields[1];
  visibilityField.Id=Hash("HudVisible");visibilityField.Name="HudVisible";
  visibilityField.AccessType=(dynamic)Enum.Parse(TypeLibrary.GetType("FieldAccessType"),"FieldAccessType_Source");
  visibilityField.BoxedValue=new BoxedValueRef(false,EbxFieldType.Boolean);
  Append(mr,"PropertyConnections",Property(presentation,Hash("Value"),contract,Hash("HudVisible")));
  Append(mr,"EventConnections",Event(transition,Hash("OnTrue"),map,unchecked((int)0x248e95b8)));
  // Native Delay starts on In; Start is not a supported input event.
  Append(mr,"EventConnections",Event(transition,Hash("OnTrue"),delay,Hash("In")));
  Append(mr,"EventConnections",Event(transition,Hash("OnFalse"),delay,unchecked((int)0x0db4b330)));
  // Recenter already rebuilds the route and force-publishes its basis.
  // A subsequent tracked refresh would replace those initialized effects again.
  dynamic spawn=map.SpawnLocationOffset;dynamic up=spawn.up;up.y=1.0f;up.z=0.0f;spawn.up=up;
  dynamic forward=spawn.forward;forward.y=0.0f;forward.z=1.0f;spawn.forward=forward;map.SpawnLocationOffset=spawn;
  dynamic alpha=ById(mini,0xcb);foreach(dynamic point in alpha.Points)if(point.X!=0.75f)point.Y=0.0f;
  // Scope current-frame event consumption to the minimap; the full native map keeps its effect.
  var emitterEntry=am.GetEbxEntry("TestData/VFX/Emitter/emittergraphexample_beamlocations_02");
  var emitter=am.GetEbx(emitterEntry);dynamic emitterGraph=emitter.RootObject;
  string emitterName="Game/UI/Effects/PersistentMap/LocatorGraph";
  emitter.SetFileGuid(new Guid("adc6d21b-00f5-4be1-835b-1fcc88bdb2ef"));
  emitterGraph.SetInstanceGuid(new AssetClassGuid(new Guid("3dca5687-a873-460b-bbb3-cdc7ce3110ce"),-1));
  emitterGraph.Name=emitterName;emitterGraph.ReadCurrentFrameEvents=true;
  // A HUD route must not use full-map size thresholds or main-scene depth to decide visibility.
  emitterGraph.IgnoreScreenAreaCulling=true;emitterGraph.IgnoreZBufferCulling=true;
  byte[] emitterBytes=SerializeResource(emitter,"locator-emitter",emitterEntry);
  var emitterAdded=am.AddEbx(emitterName,emitter,orig.EnumerateBundles().ToArray());
  emitterAdded.ModifiedEntry.DependentAssets.AddRange(emitter.Dependencies);
  var effectEntry=am.GetEbxEntry("Game/Assets/Effects/PlaceHolders/Gameplay/Abilities/FX/FX_PH_Locator_Line_Map");
  var effect=am.GetEbx(effectEntry);dynamic effectRoot=effect.RootObject;
  string effectName="Game/UI/Effects/PersistentMap/LocatorLine";
  effect.SetFileGuid(new Guid("f50bf83c-2c8d-4c2a-85f2-948e02fbbd41"));
  effectRoot.SetInstanceGuid(new AssetClassGuid(new Guid("3cd82c1f-dc6b-46db-9111-a7d57f2f6e43"),-1));
  effectRoot.Name=effectName;
  dynamic effectEmitter=ById(effect,1);
  // Camera-motion refresh can replace this effect before its first nonzero-delta emission tick.
  // Seed one beam particle at creation rather than waiting for the continuous spawn accumulator.
  dynamic beamOverrides=effectEmitter.EmitterGraphOverrides;
  dynamic firstParticle=beamOverrides.InitialParticleCount;
  firstParticle.Low=1;firstParticle.Medium=1;firstParticle.High=1;firstParticle.Ultra=1;
  beamOverrides.InitialParticleCount=firstParticle;beamOverrides.IsInitialParticleCountOverrideSet=true;
  effectEmitter.EmitterGraphOverrides=beamOverrides;
  effectEmitter.EmitterGraph=new PointerRef(new EbxImportReference{FileGuid=emitter.FileGuid,ClassGuid=emitter.RootInstanceGuid});
  byte[] effectBytes=SerializeResource(effect,"locator-effect",effectEntry);
  var effectAdded=am.AddEbx(effectName,effect,orig.EnumerateBundles().ToArray());
  effectAdded.ModifiedEntry.DependentAssets.AddRange(effect.Dependencies);
  dynamic locatorConfig=map.LocatorPathConfigData;
  locatorConfig.LocatorEffect=new PointerRef(new EbxImportReference{FileGuid=effect.FileGuid,ClassGuid=effect.RootInstanceGuid});
  map.LocatorPathConfigData=locatorConfig;
  // Keep conservative render bounds independent of the small HUD icon geometry.
  // Keep a private mesh/material variation so the full RIG marker remains untouched.
  var markerEntry=am.GetEbxEntry("Game/UI/Assets/Map/UI_Map_Marker_Icon_PlayerMarker");
  var marker=am.GetEbx(markerEntry);dynamic markerRoot=marker.RootObject;
  string markerName="Game/UI/Assets/PersistentMap/PlayerMarker";
  marker.SetFileGuid(new Guid("92d9b167-bef5-438d-a9dd-382df623dcc8"));
  markerRoot.SetInstanceGuid(new AssetClassGuid(new Guid("c140c2cd-a65e-49d7-bd20-987c27cfc2f4"),-1));markerRoot.Name=markerName;
  dynamic markerModel=Find(marker,"StaticModelEntityData");
  for(int i=0;i<markerModel.PartBoundingBoxes.Count;i++){
   dynamic box=markerModel.PartBoundingBoxes[i];dynamic lo=box.min;dynamic hi=box.max;
   lo.x=-5.0f;lo.z=-5.0f;hi.x=5.0f;hi.z=5.0f;box.min=lo;box.max=hi;markerModel.PartBoundingBoxes[i]=box;
  }
  var meshEntry=am.GetEbxEntry("game/ui/assets/map/ui_map_marker_icon_playermarker_mesh");
  var markerMesh=am.GetEbx(meshEntry);dynamic meshRoot=markerMesh.RootObject;
  string meshName="game/ui/assets/persistentmap/playermarker_mesh";
  markerMesh.SetFileGuid(new Guid("48b5a763-2f99-4126-8bf8-38108c4697a5"));
  meshRoot.SetInstanceGuid(new AssetClassGuid(new Guid("51c4be9e-7c42-4b09-87da-35d4b35bccb1"),-1));meshRoot.Name=meshName;
  var resEntry=am.GetResEntry((ulong)meshRoot.MeshSetResource);
  byte[] meshBytes;using(var stream=am.GetRes(resEntry))using(var mem=new MemoryStream()){stream.CopyTo(mem);meshBytes=mem.ToArray();}
  Guid originalChunk=new Guid(meshBytes.Skip(0x11c).Take(16).ToArray());
  byte[] vertices;using(var stream=am.GetChunk(am.GetChunkEntry(originalChunk)))using(var mem=new MemoryStream()){stream.CopyTo(mem);vertices=mem.ToArray();}
  for(int i=0;i<4;i++)foreach(int vertexOffset in new[]{i*8,i*8+4}){
   // Half4 stores 5/3 as 0x3eab; retain conservative bounds for render admission.
   ushort original=BitConverter.ToUInt16(vertices,vertexOffset);
   if((original&0x7fff)!=0x3d00)throw new InvalidDataException("Unexpected marker position encoding");
   Array.Copy(BitConverter.GetBytes((ushort)((original&0x8000)|0x3eab)),0,vertices,vertexOffset,2);
  }
  int[] meshBundles=meshEntry.EnumerateBundles().ToArray();
  Guid enlargedChunk=am.AddChunk(vertices,new Guid("e51bbfc5-7fa4-4366-bce6-a40a21bc8e6f"),null,meshBundles);
  Array.Copy(enlargedChunk.ToByteArray(),0,meshBytes,0x11c,16);
  foreach(int start in new[]{0,0x240})foreach(int boundOffset in new[]{0,8,16,24}){
   float value=BitConverter.ToSingle(meshBytes,start+boundOffset);
   if(Math.Abs(value)!=1.25f)throw new InvalidDataException("Unexpected marker mesh bounds");
   Array.Copy(BitConverter.GetBytes(value*4.0f),0,meshBytes,start+boundOffset,4);
  }
  var enlargedRes=am.AddRes(meshName,(ResourceType)resEntry.ResType,resEntry.ResMeta,meshBytes,meshBundles);
  meshRoot.MeshSetResource=new ResourceRef(enlargedRes.ResRid);
  byte[] markerMeshBytes=SerializeResource(markerMesh,"player-marker-mesh",meshEntry);
  var markerMeshAdded=am.AddEbx(meshName,markerMesh,meshBundles);
  markerMeshAdded.ModifiedEntry.DependentAssets.AddRange(markerMesh.Dependencies);
  markerMeshAdded.LinkedAssets.Add(enlargedRes);enlargedRes.LinkedAssets.Add(am.GetChunkEntry(enlargedChunk));
  markerModel.Mesh=new PointerRef(new EbxImportReference{FileGuid=markerMesh.FileGuid,ClassGuid=markerMesh.RootInstanceGuid});
  byte[] markerBytes=SerializeResource(marker,"player-marker",markerEntry);
  var markerAdded=am.AddEbx(markerName,marker,orig.EnumerateBundles().ToArray());
  markerAdded.ModifiedEntry.DependentAssets.AddRange(marker.Dependencies);
  dynamic playerConfig=map.PlayerMarkerConfig;
  playerConfig.MarkerBlueprint=new PointerRef(new EbxImportReference{FileGuid=marker.FileGuid,ClassGuid=marker.RootInstanceGuid});map.PlayerMarkerConfig=playerConfig;
  var variationEntry=am.GetEbxEntry("game/levels/root/ishimura_connected/MeshVariationDb_Win32");
  var variations=am.GetEbx(variationEntry);dynamic variationRoot=variations.RootObject;
  dynamic originalVariation=((IList)variationRoot.Entries).Cast<object>().First(x=>{
   PointerRef reference=((dynamic)x).Mesh;return reference.Type==PointerRefType.External && reference.External.FileGuid==meshEntry.Guid;
  });
  dynamic enlargedVariation=TypeLibrary.CreateObject("MeshVariationDatabaseEntry");
  enlargedVariation.Mesh=new PointerRef(new EbxImportReference{FileGuid=markerMesh.FileGuid,ClassGuid=markerMesh.RootInstanceGuid});
  enlargedVariation.VariationAssetNameHash=originalVariation.VariationAssetNameHash;
  enlargedVariation.SubVariationNameHash=originalVariation.SubVariationNameHash;enlargedVariation.DisableOccluder=originalVariation.DisableOccluder;
  foreach(dynamic originalMaterial in originalVariation.Materials){
   dynamic material=TypeLibrary.CreateObject("MeshVariationDatabaseMaterial");
   PointerRef reference=originalMaterial.Material;
   material.Material=new PointerRef(new EbxImportReference{FileGuid=markerMesh.FileGuid,ClassGuid=reference.External.ClassGuid});
   material.MaterialVariation=originalMaterial.MaterialVariation;
   material.SurfaceShaderGuid=originalMaterial.SurfaceShaderGuid;material.SurfaceShaderId=originalMaterial.SurfaceShaderId;
   enlargedVariation.Materials.Add(material);
  }
  variationRoot.Entries.Add(enlargedVariation);
  byte[] variationBytes=SerializeResource(variations,"player-marker-variations",variationEntry,new Dictionary<object,int>{{(object)enlargedVariation,((IList)variationRoot.Entries).IndexOf((object)originalVariation)}});am.ModifyEbx(variationEntry.Name,variations);
  Console.WriteLine("Private marker geometry: chunk="+enlargedChunk+" resource="+enlargedRes.ResRid.ToString("X16"));
  byte[] miniBytes=SerializeResource(mini,"minimap",orig,new Dictionary<object,int>{{(object)flow,0xfe}});
  var me=am.AddEbx(miniName,mini,orig.EnumerateBundles().ToArray());
  me.ModifiedEntry.DependentAssets.AddRange(mini.Dependencies);
  var globalEntry=am.GetEbxEntry("Game/UI/Prefabs/LPF_UI_Menu_Global");var global=am.GetEbx(globalEntry);dynamic gr=global.RootObject;
  dynamic render=ById(rig,9);
  render.SetInstanceGuid(new AssetClassGuid(1000));render.Blueprint=new PointerRef(new EbxImportReference{FileGuid=mini.FileGuid,ClassGuid=mini.RootInstanceGuid});
  render.Template=new PointerRef();render.PerInstanceOverrides.Clear();render.PageId="PersistentMap";
  render.StartEnabled=true;render.Visible=false;render.UseGameViewProjection=true;render.CenterScreen=true;
  render.EnableDepthCulling=false;render.DepthTestAgainstMainCharacter=false;render.TriggerPageViewTelemetryEvent=false;
  render.EnablePostProcessPass=true;render.AllowPostProcessMerge=false;
  render.Scale=0.0002f;render.UpdateOrder=100;
  render.RenderPass=(dynamic)Enum.Parse(TypeLibrary.GetType("RimeScreenRenderingPass"),"RimeScreenRenderingPass_BelowFlash");
  global.AddObject(render);gr.Objects.Add(new PointerRef((object)render));
  var light=am.GetEbx("Game/Prefabs/_Global/PF_CameraLight");dynamic camera=Find(light,"ChimeraShotEntityData");camera.SetInstanceGuid(new AssetClassGuid(1001));
  global.AddObject(camera);gr.Objects.Add(new PointerRef((object)camera));
  // Native map geometry and locator basis update in PostSim, before effect submission.
  // Sample in PreSim so that update consumes the host transform without rebuilding effects.
  dynamic tick=New("TimerEntityData",1002);
  // Event-target registration reads the input realm from Flags, independently of Realm.
  // An unset input realm creates the Timer but leaves its dispatch slot empty.
  tick.Flags=(uint)0x02000000;
  tick.Realm=(dynamic)Enum.Parse(TypeLibrary.GetType("Realm"),"Realm_Client");
  tick.UpdatePass=(dynamic)Enum.Parse(TypeLibrary.GetType("UpdatePass"),"UpdatePass_PreSim");
  tick.TimeDeltaType=(dynamic)Enum.Parse(TypeLibrary.GetType("TimeDeltaType"),"TimeDeltaType_World");
  tick.DefaultDirection=(dynamic)Enum.Parse(TypeLibrary.GetType("TimerDirection"),"TimerDirection_Up");
  tick.Min=0.0f;tick.Max=0.0001f;tick.StartTime=0.0f;tick.Speed=1.0f;
  tick.AutoPlay=false;tick.Looping=true;tick.RestartOnGoal=false;
  global.AddObject(tick);gr.Objects.Add(new PointerRef((object)tick));
  Append(gr,"EventConnections",Event(tick,Hash("OnMax"),camera,Hash("Update")));
  dynamic multiply=ById(rig,0xe);multiply.SetInstanceGuid(new AssetClassGuid(1003));
  dynamic local=multiply.In1;dynamic offset=local.trans;offset.x=3.3f;offset.y=1.8f;offset.z=5.0f;local.trans=offset;multiply.In1=local;
  global.AddObject(multiply);gr.Objects.Add(new PointerRef((object)multiply));
  // The multiplier publishes the host pose; the native PostSim map update owns locator sync.
  Append(gr,"PropertyConnections",Property(multiply,Hash("Out"),render,Hash("BlueprintTransform")));
  Append(gr,"PropertyConnections",Property(camera,Hash("Transform"),multiply,Hash("In2")));
  // Visible hides presentation without disabling the widget or clearing native map scenes.
  // The exported field and native map visibility have the same owner.
  Append(gr,"PropertyConnections",Property(render,Hash("HudVisible"),render,Hash("Visible")));
  // Play subscribes the registered Timer to its selected update pass.
  // Convert the existing visibility output to events without introducing another visibility owner.
  var followStateSource=am.GetEbx(orig);dynamic followState=ById(followStateSource,0x110);
  followState.SetInstanceGuid(new AssetClassGuid(1004));followState.Bool=false;
  followState.TriggerOnStart=true;followState.TriggerOnPropertyChange=true;followState.AlwaysSend=false;
  global.AddObject(followState);gr.Objects.Add(new PointerRef((object)followState));
  Append(gr,"PropertyConnections",Property(render,Hash("HudVisible"),followState,Hash("Bool")));
  Append(gr,"EventConnections",Event(followState,Hash("OnTrue"),camera,Hash("Update")));
  Append(gr,"EventConnections",Event(followState,Hash("OnTrue"),tick,Hash("Play")));
  Append(gr,"EventConnections",Event(followState,Hash("OnFalse"),tick,Hash("Pause")));

  byte[] globalBytes=SerializeResource(global,"global",globalEntry);am.ModifyEbx(globalEntry.Name,global);
  var project=new FrostyProject();project.ModSettings.Title="Persistent native map + tracked wayfinder";project.ModSettings.Author="Local";project.ModSettings.Version="0.2.23-trial";project.ModSettings.Category="User Interface";
  project.ModSettings.Description="Native player marker with small private vertex geometry and conservative render bounds. The map owns position, heading and lifetime. Preserves native tram scene lifecycle, selected-objective output storage and locator updates. Native path flashing and some camera-turn sweep may remain.";
  project.Save(Path.Combine(outputDirectory,"PersistentMap.fbproject"));am.ModifyEbx(me.Name,mini,miniBytes);am.ModifyEbx(globalEntry.Name,global,globalBytes);am.ModifyEbx(emitterAdded.Name,emitter,emitterBytes);am.ModifyEbx(effectAdded.Name,effect,effectBytes);am.ModifyEbx(variationEntry.Name,variations,variationBytes);am.ModifyEbx(markerAdded.Name,marker,markerBytes);am.ModifyEbx(markerMeshAdded.Name,markerMesh,markerMeshBytes);project.WriteToMod(Path.Combine(outputDirectory,"PersistentMap.fbmod"),project.ModSettings);
  Console.WriteLine("Saved project and mod.");
 }catch(Exception e){Console.WriteLine(e);Environment.ExitCode=1;}}
}
