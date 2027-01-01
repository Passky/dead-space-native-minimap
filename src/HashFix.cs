using System;using System.IO;using System.Linq;using System.Reflection;using System.Collections;using System.Collections.Generic;using FrostySdk;using FrostySdk.IO;using FrostySdk.Ebx;using FrostySdk.Attributes;
class HashFix {
 class Data {
  public byte[] Bytes;public int Start;public List<int> Objects=new List<int>();public Dictionary<int,int> Arrays=new Dictionary<int,int>();public Dictionary<int,int> Boxes=new Dictionary<int,int>();
  public int I(int p){return BitConverter.ToInt32(Bytes,p);}public uint U(int p){return BitConverter.ToUInt32(Bytes,p);}
  public Data(byte[] b){Bytes=b;int p=12;int fx=0,xx=0;while(p<b.Length){string tag=System.Text.Encoding.ASCII.GetString(b,p,4);int size=I(p+4);if(tag=="EBXD")Start=(p+8+15)&~15;if(tag=="EFIX")fx=p+8;if(tag=="EBXX")xx=p+8;p+=size+8;p=(p+1)&~1;}
   p=fx+16;int nc=I(p);p+=4+nc*16;int ns=I(p);p+=4+ns*4;p+=4;int no=I(p);p+=4;for(int i=0;i<no;i++)Objects.Add(Start+I(p+i*4));
   int na=I(xx),nb=I(xx+4);for(int i=0;i<na;i++){int q=xx+8+i*16;Arrays.Add(Start+I(q),q);}for(int i=0;i<nb;i++){int q=xx+8+na*16+i*16;Boxes.Add(Start+I(q),q);}
  }
 }
 static Data oldData,newData;static MethodInfo getClass;static object writer;static HashSet<int> fixedArrays,fixedBoxes;static Dictionary<object,int> arrayDonors;
 static void Put(int p,uint value){Buffer.BlockCopy(BitConverter.GetBytes(value),0,newData.Bytes,p,4);}
 static EbxClass Class(Type t){return (EbxClass)getClass.Invoke(writer,new object[]{t});}
 static void Walk(object value,int a,int b){
  foreach(var p in value.GetType().GetProperties(BindingFlags.Public|BindingFlags.Instance)){
   var m=p.GetCustomAttribute<EbxFieldMetaAttribute>();if(m==null||p.GetCustomAttribute<IsTransientAttribute>()!=null)continue;
   int pa=a+(int)m.Offset,pb=b+(int)m.Offset;object v=p.GetValue(value,null);
   if(m.Type==EbxFieldType.Struct){Walk(v,pa,pb);}
   else if(m.Type==EbxFieldType.Array){
    IList list=(IList)v;if(list.Count==0)continue;
    int oa=pa+oldData.I(pa),ob=pb+newData.I(pb);
    int newRow=newData.Arrays[ob];
    if(!oldData.Arrays.ContainsKey(oa))throw new InvalidDataException("New array type has no original descriptor: "+value.GetType().Name+"."+p.Name);
    int oldRow=oldData.Arrays[oa];Put(newRow+8,oldData.U(oldRow+8));fixedArrays.Add(newRow);
    if(m.ArrayType==EbxFieldType.Struct){
     int stride=Class(list[0].GetType()).Size;int oldCount=oldData.I(oldRow+4);
     for(int i=0;i<list.Count;i++){
      int donor=i;
      // Appended clones need an explicit source element for nested array descriptors.
      if(i>=oldCount && (arrayDonors==null || !arrayDonors.TryGetValue(list[i],out donor)))continue;
      Walk(list[i],oa+donor*stride,ob+i*stride);
     }
    }
   }
   else if(m.Type==EbxFieldType.BoxedValueRef){
    BoxedValueRef box=(BoxedValueRef)v;if(box.Value==null)continue;
    int oa=pa+8+oldData.I(pa+8),ob=pb+8+newData.I(pb+8);
    if(!oldData.Boxes.ContainsKey(oa))throw new InvalidDataException("Missing boxed descriptor: "+value.GetType().Name+"."+p.Name);
    int oldRow=oldData.Boxes[oa],newRow=newData.Boxes[ob];Put(newRow+8,oldData.U(oldRow+8));fixedBoxes.Add(newRow);
    if(box.Type==EbxFieldType.Struct)Walk(box.Value,oa,ob);
   }
  }
 }
 public static byte[] Repair(byte[] original,byte[] changed,EbxAsset asset,EbxBaseWriter w,Dictionary<object,int> appendedArrayDonors=null){
  arrayDonors=appendedArrayDonors;
  oldData=new Data(original);newData=new Data(changed);writer=w;getClass=w.GetType().GetMethod("GetClass",BindingFlags.NonPublic|BindingFlags.Instance,null,new Type[]{typeof(Type)},null);fixedArrays=new HashSet<int>();fixedBoxes=new HashSet<int>();
  var objects=asset.Objects.ToList();for(int i=0;i<objects.Count;i++){
   int id=((AssetClassGuid)((dynamic)objects[i]).GetInstanceGuid()).InternalId;if(i==0)id=0;
   // Appended entities with arrays need the matching original entity's descriptors.
   int donor;if(id>=oldData.Objects.Count && arrayDonors!=null && arrayDonors.TryGetValue(objects[i],out donor))id=donor;
   if(id<0||id>=oldData.Objects.Count)continue;
   Walk(objects[i],oldData.Objects[id],newData.Objects[i]);
  }
  Console.WriteLine("Repaired descriptors: "+fixedArrays.Count+"/"+newData.Arrays.Count+" arrays, "+fixedBoxes.Count+"/"+newData.Boxes.Count+" boxes.");
  foreach(int row in newData.Arrays.Values)if(!fixedArrays.Contains(row)&&newData.U(row+8)==0)throw new InvalidDataException("Unresolved array descriptor.");
  foreach(int row in newData.Boxes.Values)if(!fixedBoxes.Contains(row)&&newData.U(row+8)==0)throw new InvalidDataException("Unresolved box descriptor.");
  return changed;
 }
}
