using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using Rhino;
using Rhino.Display;
using Rhino.DocObjects;
using Rhino.Geometry;
using RhinoSceneFlow.Core;

namespace RhinoSceneFlow.Plugin;

public sealed class PlantInstance
{
    public string Kind {get;set;}="plant";
    public Guid Asset {get;set;}
    public string Image {get;set;}="";
    public string Sha256 {get;set;}="";
    public string ScientificName {get;set;}="";
    public double WidthMeters {get;set;}
    public double HeightMeters {get;set;}
    public double SpacingMeters {get;set;}=1;
    public double Scale {get;set;}=1;
    public bool Mirror {get;set;}
    public double AnchorU {get;set;}=.5;
    public double AnchorV {get;set;}
}
public static class PlantService
{
    internal const string Key="RhinoSceneFlow.Plant.v1";
    public static MaterialLibrary Library=>new(Path.Combine(SceneFlowPlugin.Instance.MaterialDirectory,"Plants"));
    public static MaterialLibrary Cutouts=>new(Path.Combine(SceneFlowPlugin.Instance.MaterialDirectory,"Cutouts"));
    internal static readonly Dictionary<uint,Guid> Selected=[];
    private static readonly Dictionary<string,(DateTime Stamp,long Length,RgbaTexture Image)> images=[];
    private static PlantConduit? conduit;
    private static readonly Dictionary<(string Root,Guid Id),(DateTime Next,DateTime Stamp,MaterialAsset Asset)> seasonalAssets=[];
    internal static string? SeasonOverride;
    internal static string CurrentSeason=>SeasonOverride??PluginPreferences.Load().Season;
    internal static void RefreshSeasons(){seasonalAssets.Clear();foreach(var doc in RhinoDoc.OpenDocuments())doc.Views.Redraw();}
    internal static (PlantBillboard Billboard,string Path) Seasonal(PlantBillboard plant,string path,Guid assetId,CameraProjection camera,BillboardSettings? settings=null,MaterialLibrary? library=null,string? displaySeason=null)
    {
        library??=Library;settings??=Settings;displaySeason??=CurrentSeason;var key=(library.Root,assetId);var now=DateTime.UtcNow;
        if(!seasonalAssets.TryGetValue(key,out var cached)||cached.Next<=now)
        {
            try{var stamp=File.GetLastWriteTimeUtc(Path.Combine(library.AssetDirectory(assetId),"asset.json"));var found=cached.Asset!=null&&cached.Stamp==stamp?cached.Asset:library.Get(assetId);seasonalAssets[key]=cached=(now.AddSeconds(1),stamp,found);}
            catch(FileNotFoundException){return(plant,path);}catch(DirectoryNotFoundException){return(plant,path);}
        }
        var asset=cached.Asset;bool plan=settings.Mode=="plan"||settings.Mode=="auto"&&PlantBillboard.Elevation(camera,plant.Anchor)>=settings.PlanAngle;
        string season=Seasons.Effective(asset,displaySeason);bool hasPlan=plan&&(Seasons.Has(asset,season,true)||Seasons.Has(asset,"summer",true));
        string slot=Seasons.Slot(asset,displaySeason,hasPlan);string selected=library.MapPath(asset,slot);var image=Image(selected,asset.Sha256[slot]);
        if(!hasPlan)
        {
            var v=asset.Seasonal.Variants.GetValueOrDefault(Seasons.Has(asset,season)?season:"summer");
            return(plant with{Image=image,Width=v?.ElevationWidthMeters is double width?width*plant.Width/asset.WidthMeters:plant.Width,AnchorU=v?.AnchorU??plant.AnchorU},selected);
        }
        double scale=plant.Width/asset.WidthMeters;double crown=asset.Seasonal.Variants[Seasons.Has(asset,season,true)?season:"summer"].CrownWidthMeters*scale;
        return(plant with{Image=image,BaseAnchor=plant.Anchor,PhysicalHeight=plant.Height,Anchor=plant.Anchor+new Vec3(0,0,plant.Height*settings.PlanHeightRatio),Width=crown,Height=crown*image.Height/image.Width,AnchorU=.5,AnchorV=.5,IsPlan=true},selected);
    }
    internal static bool Suppress;
    public static BillboardSettings Settings
    {
        get
        {
            string json=SceneFlowPlugin.Instance.Settings.GetString("PlantBillboards","{}");var value=JsonSerializer.Deserialize<BillboardSettings>(json,MaterialLibrary.Json)!;
            if(!json.Contains("planAngle",StringComparison.OrdinalIgnoreCase)){value.PlanAngle=Math.Clamp(value.Angle+value.Transition+1,75,90);value.Transition=Math.Min(value.Transition,value.PlanAngle-value.Angle-.1);}value.Validate();return value;
        }
        set{value.Validate();SceneFlowPlugin.Instance.Settings.SetString("PlantBillboards",JsonSerializer.Serialize(value,MaterialLibrary.Json));SceneFlowPlugin.Instance.SaveSettings();foreach(var d in RhinoDoc.OpenDocuments())d.Views.Redraw();}
    }
    internal static void Start(){conduit=new(){Enabled=true};PlantGroups.Start();PlantEditing.Start();RhinoDoc.CloseDocument+=Closed;}
    private static void Closed(object? sender,DocumentEventArgs e){PlantGroups.Close(e.Document.RuntimeSerialNumber);Selected.Remove(e.Document.RuntimeSerialNumber);PlantTool.StopDocument(e.Document.RuntimeSerialNumber);}
    internal static void Stop(){PlantEditing.Stop();PlantGroups.Stop();RhinoDoc.CloseDocument-=Closed;if(conduit!=null){conduit.Enabled=false;conduit.Release();conduit=null;}images.Clear();Selected.Clear();}
    public static bool IsPlant(RhinoObject obj)=>obj.Attributes.GetUserString(Key)!=null||PlantGroups.IsGroup(obj);
    public static PlantInstance? Read(RhinoObject obj)=>obj.Attributes.GetUserString(Key) is string s?JsonSerializer.Deserialize<PlantInstance>(s,MaterialLibrary.Json):null;
    internal static RgbaTexture Image(string path,string hash="")
    {
        var file=new FileInfo(path);if(!file.Exists)throw new FileNotFoundException("植物素材丢失。",path);
        if(images.TryGetValue(path,out var cached)&&cached.Stamp==file.LastWriteTimeUtc&&cached.Length==file.Length)return cached.Image;
        if(hash.Length>0&&!RandomImage.Hash(path).Equals(hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("植物图片校验失败。");
#if SCENEFLOW_MAC
        var result=RasterFile.Read(path,8192,"植物 PNG 最大 8192 像素。");
#else
        using var input=File.OpenRead(path);
        using var source=new System.Drawing.Bitmap(input);if(source.Width>8192||source.Height>8192)throw new ArgumentException("植物 PNG 最大 8192 像素。");
        using var bitmap=new System.Drawing.Bitmap(source.Width,source.Height,PixelFormat.Format32bppArgb);using(var g=System.Drawing.Graphics.FromImage(bitmap))g.DrawImageUnscaled(source,0,0);
        var bits=bitmap.LockBits(new(0,0,bitmap.Width,bitmap.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);var rgba=new byte[bitmap.Width*bitmap.Height*4];var row=new byte[bitmap.Width*4];
        try{for(int y=0;y<bitmap.Height;y++){Marshal.Copy(bits.Scan0+y*bits.Stride,row,0,row.Length);for(int x=0;x<bitmap.Width;x++){int p=(y*bitmap.Width+x)*4;rgba[p]=row[x*4+2];rgba[p+1]=row[x*4+1];rgba[p+2]=row[x*4];rgba[p+3]=row[x*4+3];}}}finally{bitmap.UnlockBits(bits);}
        var result=new RgbaTexture(bitmap.Width,bitmap.Height,rgba);
#endif
        if(images.Count>=32||images.Values.Sum(v=>v.Image.Pixels.LongLength)+result.Pixels.LongLength>256L*1024*1024)images.Clear();images[path]=(file.LastWriteTimeUtc,file.Length,result);return result;
    }
    public static MaterialAsset Import(MaterialAsset asset,string path,bool cutout=false)
    {
        if(cutout)
        {
            if(asset.Cutout==null||asset.Plant!=null)throw new ArgumentException("请选择人物或其他素材类型。");
            asset.Cutout.Validate();
        }
        else
        {
            if(asset.Plant==null)throw new ArgumentException("需要植物科学分类。");asset.Plant.Validate();
        }
        var image=Image(path);int transparent=0,visible=0,left=image.Width,top=image.Height,right=0,bottom=0;
        for(int y=0;y<image.Height;y++)for(int x=0;x<image.Width;x++){byte a=image.Pixels[(y*image.Width+x)*4+3];if(a==0)transparent++;if(a>2){visible++;left=Math.Min(left,x);right=Math.Max(right,x+1);top=Math.Min(top,y);bottom=Math.Max(bottom,y+1);}}
        if(transparent<image.Width*image.Height*.01||visible<16)throw new ArgumentException(cutout?"A cutout needs visible content and true transparency.":"植物必须是含真实透明背景与可见植株的 PNG，不能使用白底或棋盘格图片。");
        string temp=Path.Combine(Path.GetTempPath(),"SceneFlowPlant-"+Guid.NewGuid().ToString("N")+".png");
        try
        {
#if SCENEFLOW_MAC
            using(var output=File.Create(temp))RasterFile.WriteCropPng(output,image,left,top,right-left,bottom-top);
#else
            using var input=File.OpenRead(path);
            using var source=new System.Drawing.Bitmap(input);using var crop=source.Clone(new System.Drawing.Rectangle(left,top,right-left,bottom-top),PixelFormat.Format32bppArgb);crop.Save(temp,ImageFormat.Png);
#endif
            asset=MaterialLibrary.Clone(asset);asset.WidthMeters=asset.HeightMeters*(right-left)/(bottom-top);asset.Randomization=new();
            double weighted=0,total=0;for(int y=Math.Max(top,bottom-Math.Max(2,(bottom-top)/100));y<bottom;y++)for(int x=left;x<right;x++){double a=image.Pixels[(y*image.Width+x)*4+3];weighted+=(x+.5-left)*a;total+=a;}
            double anchor=total>0?Math.Clamp(weighted/total/(right-left),0,1):.5;
            if(cutout){asset.Cutout!.AnchorU=anchor;asset.Seasonal=new(){FollowSeason=false};asset.Randomization.Reason="";}
            else{asset.Plant!.AnchorU=anchor;asset.Plant.AnchorV=0;}
            return (cutout?Cutouts:Library).Import(asset,new Dictionary<string,string>{{"baseColor",temp}});
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static Guid[] Place(RhinoDoc doc,Guid assetId,Point3d[] points,int seed=42,double minScale=1,double maxScale=1,bool mirror=true,bool cutout=false)
    {
        NamedViewExportService.RequireActive(doc);
        if(points.Length is <1 or >10000||points.Any(p=>!p.IsValid)||!double.IsFinite(minScale)||!double.IsFinite(maxScale)||minScale<=0||maxScale<minScale||maxScale>100)throw new ArgumentException("种植位置或缩放范围无效（最多 10000 株）。");
        var library=cutout?Cutouts:Library;var a=library.Get(assetId);
        if(cutout?a.Cutout==null:a.Plant==null)throw new ArgumentException("素材类型不匹配。");
        library.Verify(a);string path=library.MapPath(a,"baseColor");Image(path,a.Sha256["baseColor"]);
        string kind=a.Cutout?.Kind??"plant";
        string group=a.Plant?.ScientificName??(kind=="people"?"People":"Other");
        string name=a.Plant?.ScientificName??a.Name;
        var random=new Random(seed);var ids=new List<Guid>();uint undo=doc.BeginUndoRecord(cutout?"SceneFlow Place Cutout":"SceneFlow 种植");
        try
        {
            foreach(var p in points)
            {
                var item=new PlantInstance{Kind=kind,Asset=a.Id,Image=path,Sha256=a.Sha256["baseColor"],ScientificName=group,WidthMeters=a.WidthMeters,HeightMeters=a.HeightMeters,Scale=minScale+random.NextDouble()*(maxScale-minScale),Mirror=mirror&&random.NextDouble()<.5,AnchorU=a.Plant?.AnchorU??a.Cutout!.AnchorU,AnchorV=a.Plant?.AnchorV??0};
                var attrs=new ObjectAttributes{Name=name+" · "+(ids.Count+1).ToString("000")};attrs.SetUserString(Key,JsonSerializer.Serialize(item,MaterialLibrary.Json));var id=doc.Objects.AddPoint(p,attrs);if(id==Guid.Empty)throw new InvalidOperationException("无法建立素材对象。");ids.Add(id);
            }
        }
        catch{foreach(var id in ids)doc.Objects.Delete(id,true);throw;}
        finally{if(undo!=0)doc.EndUndoRecord(undo);doc.Views.Redraw();}if(!cutout)Selected[doc.RuntimeSerialNumber]=assetId;return ids.ToArray();
    }
    public static object Scatter(RhinoDoc doc,Guid asset,Guid surfaceId,int count,double spacingMeters,int seed,double minScale,double maxScale,bool mirror)
    {
        NamedViewExportService.RequireActive(doc);if(count<1||count>10000||!double.IsFinite(spacingMeters)||spacingMeters<0)throw new ArgumentException("数量或间距无效。");
        var obj=doc.Objects.FindId(surfaceId)??throw new ArgumentException("种植曲面不存在。");using var geometry=obj.Geometry.Duplicate();using var mesh=new Mesh();
        if(geometry is Mesh m)mesh.Append(m);
        else
        {
            using var brep=geometry switch{Brep b=>b.DuplicateBrep(),Extrusion e=>e.ToBrep(),Surface s=>s.ToBrep(),_=>throw new ArgumentException("选择网格、曲面或多重曲面区域。")};
            foreach(var part in Mesh.CreateFromBrep(brep,MeshingParameters.Default)??[]){mesh.Append(part);part.Dispose();}
        }
        mesh.Faces.ConvertQuadsToTriangles();var cumulative=new List<double>();double area=0;
        foreach(var f in mesh.Faces){var a=(Point3d)mesh.Vertices[f.A];var b=(Point3d)mesh.Vertices[f.B];var c=(Point3d)mesh.Vertices[f.C];area+=Vector3d.CrossProduct(b-a,c-a).Length*.5;cumulative.Add(area);}
        if(area<=0)throw new ArgumentException("区域没有有效面积。");
        double spacing=spacingMeters*RhinoMath.UnitScale(UnitSystem.Meters,doc.ModelUnitSystem);var cells=new Dictionary<(long,long,long),List<Point3d>>();var points=new List<Point3d>();var rng=new Random(seed);
        for(int attempt=0;attempt<Math.Min(2_000_000,count*300)&&points.Count<count;attempt++)
        {
            int index=cumulative.BinarySearch(rng.NextDouble()*area);if(index<0)index=~index;index=Math.Min(index,mesh.Faces.Count-1);var f=mesh.Faces[index];double u=Math.Sqrt(rng.NextDouble()),v=rng.NextDouble();
            var a=(Point3d)mesh.Vertices[f.A];var p=a+(mesh.Vertices[f.B]-a)* (u*(1-v))+(mesh.Vertices[f.C]-a)*(u*v);
            var key=spacing>0?((long)Math.Floor(p.X/spacing),(long)Math.Floor(p.Y/spacing),(long)Math.Floor(p.Z/spacing)):(0L,0L,0L);bool valid=true;
            if(spacing>0)for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)for(int z=-1;z<=1;z++)if(cells.TryGetValue((key.Item1+x,key.Item2+y,key.Item3+z),out var near)&&near.Any(q=>q.DistanceToSquared(p)<spacing*spacing))valid=false;
            if(!valid)continue;points.Add(p);if(!cells.TryGetValue(key,out var cell))cells[key]=cell=[];cell.Add(p);
        }
        if(points.Count==0)throw new InvalidOperationException("间距限制下无法放置植物。");var ids=Place(doc,asset,points.ToArray(),seed,minScale,maxScale,mirror);return new{objects=ids,requested=count,placed=ids.Length,limited=ids.Length<count};
    }
    internal static PlantBillboard Billboard(RhinoDoc doc,RhinoObject obj)
    {
        var item=Read(obj)??throw new ArgumentException("不是植物对象。");if(obj.Geometry is not Rhino.Geometry.Point point)throw new InvalidDataException("植物锚点类型无效。");
        double scale=RhinoMath.UnitScale(UnitSystem.Meters,doc.ModelUnitSystem)*item.Scale;
        if(!double.IsFinite(scale)||scale<=0||!double.IsFinite(item.WidthMeters)||item.WidthMeters<=0||!double.IsFinite(item.HeightMeters)||item.HeightMeters<=0)throw new InvalidDataException("植物尺寸无效。");
        string path=InstanceImage(item);
        return new(obj.Id.ToString(),item.ScientificName,obj.Name,new(point.Location.X,point.Location.Y,point.Location.Z),item.WidthMeters*scale,item.HeightMeters*scale,item.AnchorU,item.AnchorV,item.Mirror,Image(path,item.Sha256)){Kind=item.Kind,AssetId=item.Asset};
    }
    internal static string InstanceImage(PlantInstance item, MaterialLibrary? plantLibrary = null)
    {
        if (File.Exists(item.Image)) return item.Image;

        var library = item.Kind == "plant" ? plantLibrary ?? Library : Cutouts;
        var asset = library.Get(item.Asset);
        if (!asset.Sha256.TryGetValue("baseColor", out var hash) ||
            !hash.Equals(item.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The asset library image does not match the saved plant or cutout.");
        return library.MapPath(asset, "baseColor");
    }
    internal static IEnumerable<(RhinoObject Object,PlantBillboard Billboard,bool Manual,string Path)> Drawables(RhinoDoc doc,RhinoViewport viewport)
    {
        var settings=Settings;var library=Library;string season=CurrentSeason;foreach(var obj in Visible(doc,viewport))foreach(var entry in DrawablesFor(doc,obj,viewport,settings,library,season))yield return entry;
    }
    private static IEnumerable<(RhinoObject Object,PlantBillboard Billboard,bool Manual,string Path)> DrawablesFor(RhinoDoc doc,RhinoObject obj,RhinoViewport viewport,BillboardSettings settings,MaterialLibrary library,string season)
    {
        var camera=Camera(viewport);
        if(PlantGroups.IsGroup(obj)){foreach(var entry in PlantGroups.Drawables(doc,obj,library)){var resolved=Seasonal(entry.Billboard,entry.Path,entry.Billboard.AssetId,camera,settings,library,season);yield return(entry.Object,resolved.Billboard,entry.Manual,resolved.Path);}}
        else
        {
            var item=Read(obj)!;var billboard=Billboard(doc,obj);
            var resolved=item.Kind=="plant"?Seasonal(billboard,InstanceImage(item,library),item.Asset,camera,settings,library,season):(Billboard:billboard,Path:InstanceImage(item));
            yield return(obj,resolved.Billboard,false,resolved.Path);
        }
    }
    internal static IEnumerable<(RhinoObject Object,PlantBillboard Billboard,bool Manual,string Path)> NativeDrawables(RhinoDoc doc,RhinoViewport viewport)
    {
        var settings=Settings;var library=Library;string season=CurrentSeason;
        foreach(var obj in Visible(doc,viewport))
        {
            (RhinoObject Object,PlantBillboard Billboard,bool Manual,string Path)[] entries;
            try{entries=DrawablesFor(doc,obj,viewport,settings,library,season).ToArray();}
            catch(Exception ex){System.Diagnostics.Debug.WriteLine("SceneFlow plant display: "+ex.Message);continue;}
            foreach(var entry in entries)yield return entry;
        }
    }
    internal static PlantBillboard[] Snapshot(RhinoDoc doc,RhinoViewport viewport,RhinoViewport? visibility=null)
    {
        foreach(var obj in Visible(doc,visibility??viewport).Where(PlantGroups.IsGroup))PlantGroups.RequireReady(doc,obj);
        var result=new List<PlantBillboard>();var used=new HashSet<RgbaTexture>();long bytes=0;
        var settings=Settings;var library=Library;string season=CurrentSeason;
        foreach(var entry in Visible(doc,visibility??viewport).SelectMany(o=>DrawablesFor(doc,o,viewport,settings,library,season)))
        {
            if(PlantGroups.IsGroup(entry.Object)&&PlantGroups.IsBusy(doc,entry.Object.Id))throw new InvalidOperationException("种植布局正在更新，请计算完成后再导出。");
            var item=entry.Billboard;if(used.Add(item.Image))bytes+=item.Image.Pixels.LongLength;
            if(bytes>512L*1024*1024)throw new InvalidOperationException("当前视图的独立植物图片超过 512 MiB，请减少图片分辨率或种类。");result.Add(item);
        }
        return result.ToArray();
    }
    internal static RhinoObject[] Visible(RhinoDoc doc,RhinoViewport vp)=>doc.Objects.GetObjectList(new ObjectEnumeratorSettings{NormalObjects=true,LockedObjects=true,HiddenObjects=false,VisibleFilter=true,ViewportFilter=vp,IdefObjects=false}).Where(IsPlant).Where(o=>
    {var layer=doc.Layers[o.Attributes.LayerIndex];var seen=new HashSet<Guid>();while(layer!=null){if(!seen.Add(layer.Id)||!layer.IsVisible||!layer.PerViewportIsVisible(vp.Id))return false;if(layer.ParentLayerId==Guid.Empty)return true;layer=doc.Layers.FindId(layer.ParentLayerId);}return false;}).ToArray();
    internal static void PrepareDrag(RhinoDoc doc,RhinoViewport vp,(RhinoObject Object,PlantBillboard Billboard,bool Manual,string Path) entry)=>conduit?.PrepareDrag(doc,vp,entry);
    internal static void EndDrag()=>conduit?.EndDrag();
    internal static void DrawDrag(DisplayPipeline display,RhinoViewport vp)=>conduit?.DrawDrag(display,vp);
    internal static CameraProjection Camera(RhinoViewport vp)
    {vp.GetFrustum(out double l,out double r,out double b,out double t,out double n,out double f);Vec3 V(Vector3d v)=>new(v.X,v.Y,v.Z);var p=vp.CameraLocation;return new(new(p.X,p.Y,p.Z),V(vp.CameraX),V(vp.CameraY),V(vp.CameraZ),l,r,b,t,n,f,vp.IsParallelProjection);}
}

internal sealed class PlantConduit:DisplayConduit
{
    private readonly Dictionary<(string Path,int Resolution),PlantPreviewGeometry> previews=[];
    private PlantPreviewGeometry? pinned;
    private (string Path,int Resolution) pinnedKey;
    private (RhinoObject Object,PlantBillboard Billboard,bool Manual,string Path)? dragEntry;
    private uint dragDocument;
    private BillboardSettings? dragSettings;
    internal void PrepareDrag(RhinoDoc doc,RhinoViewport vp,(RhinoObject Object,PlantBillboard Billboard,bool Manual,string Path) entry)
    {
        EndDrag();dragSettings=PlantService.Settings;
        pinned=GetPreview(entry.Billboard,entry.Path,vp,PlantService.Camera(vp),dragSettings,out pinnedKey);dragEntry=entry;dragDocument=doc.RuntimeSerialNumber;
    }
    internal void EndDrag(){dragEntry=null;pinned=null;dragSettings=null;dragDocument=0;}
    internal void DrawDrag(DisplayPipeline display,RhinoViewport vp)
    {
        if(dragEntry is not {} entry||pinned==null||dragSettings==null||!PlantEditing.IsActive(dragDocument))return;
        entry.Billboard=PlantEditing.Preview(entry.Billboard,entry.Object.Id);
        DrawEntry(display,vp,PlantService.Camera(vp),dragSettings,entry,pinned,false,true,true);
    }
    private PlantPreviewGeometry GetPreview(PlantBillboard p,string path,RhinoViewport vp,CameraProjection camera,BillboardSettings settings,out (string Path,int Resolution) key)
    {
        var axes=p.Axes(camera,settings);var pa=camera.Project(p.Anchor);var pb=camera.Project(p.Anchor+axes.Up*p.Height);
        double screen=pa.W>0&&pb.W>0?Math.Abs(pa.Y/pa.W-pb.Y/pb.W)*vp.Size.Height/2:512;
        key=(path,screen>384?512:256);if(previews.TryGetValue(key,out var value))return value;
        value=new(path,p.Image,key.Resolution);
        if(previews.Count>=16||previews.Values.Sum(v=>v.Bytes)+value.Bytes>256L*1024*1024)
        {
            foreach(var old in previews.Values)if(!ReferenceEquals(old,pinned))old.Dispose();previews.Clear();
            if(pinned!=null)previews[pinnedKey]=pinned;
        }
        previews[key]=value;return value;
    }
    private void DrawEntry(DisplayPipeline display,RhinoViewport vp,CameraProjection camera,BillboardSettings settings,(RhinoObject Object,PlantBillboard Billboard,bool Manual,string Path) entry,PlantPreviewGeometry geometry,bool context,bool selected,bool outlined)
    {
        var p=entry.Billboard;var axes=p.Axes(camera,settings);var depthOffset=camera.Back*(Math.Max(p.Width,p.Height)*1e-5);
        var x=axes.Right*(p.Width*(p.Mirror?-1:1));var y=axes.Up*p.Height;var origin=p.Anchor-x*p.AnchorU-y*p.AnchorV+depthOffset;
        var normal=axes.Right.Cross(axes.Up);var transform=Transform.Identity;transform.M00=x.X;transform.M10=x.Y;transform.M20=x.Z;transform.M01=y.X;transform.M11=y.Y;transform.M21=y.Z;transform.M02=normal.X;transform.M12=normal.Y;transform.M22=normal.Z;transform.M03=origin.X;transform.M13=origin.Y;transform.M23=origin.Z;
        display.PushModelTransform(transform);
        try
        {
            for(int i=7;i>=0;i--)if(geometry.Meshes[i].Faces.Count>0)display.DrawMeshShaded(geometry.Meshes[i],context?contextMaterials[i]:geometry.Materials[i]);
            // Selection lines are UI feedback: never let them write depth or cast shadows.
            if(!context&&outlined)DrawOutline(display,geometry,selected,entry.Manual);
        }
        finally{display.PopModelTransform();}
    }
    private static void DrawOutline(DisplayPipeline display,PlantPreviewGeometry geometry,bool selected,bool manual)
    {
        display.PushDepthTesting(true);display.PushDepthWriting(false);
        try{display.DrawLines(geometry.Outline,selected?System.Drawing.Color.Lime:manual?System.Drawing.Color.Cyan:System.Drawing.Color.Orange,selected?3:1);}
        finally{display.PopDepthWriting();display.PopDepthTesting();}
    }
    private sealed record LockStyle(DisplayPipelineAttributes.LockedObjectUse Usage,System.Drawing.Color Color,int Transparency,bool Ghost,bool Behind,bool Layers);
    private readonly Dictionary<Guid,Stack<LockStyle>> lockStyles=[];
    private readonly DisplayMaterial[] contextMaterials=Enumerable.Range(1,8).Select(level=>new DisplayMaterial(System.Drawing.Color.FromArgb(170,170,170),1-level/8.0){IsTwoSided=true,BackDiffuse=System.Drawing.Color.FromArgb(170,170,170),BackTransparency=1-level/8.0}).ToArray();
    protected override void PreDrawObjects(DrawEventArgs e)
    {
        if(!PlantEditing.IsActive(e.RhinoDoc.RuntimeSerialNumber))return;
        var a=e.Display.DisplayPipelineAttributes;if(!lockStyles.TryGetValue(e.Viewport.Id,out var stack))lockStyles[e.Viewport.Id]=stack=new();
        stack.Push(new(a.LockedObjectUsage,a.LockedColor,a.LockedObjectTransparency,a.GhostLockedObjects,a.LockedObjectsDrawBehindOthers,a.LayersFollowLockUsage));
        a.LockedObjectUsage=DisplayPipelineAttributes.LockedObjectUse.SpecifyColor;a.LockedColor=System.Drawing.Color.FromArgb(170,170,170);a.LockedObjectTransparency=0;a.GhostLockedObjects=false;a.LockedObjectsDrawBehindOthers=false;a.LayersFollowLockUsage=true;
    }
    private void RestoreLockStyle(DrawEventArgs e)
    {
        if(!lockStyles.TryGetValue(e.Viewport.Id,out var stack)||!stack.TryPop(out var saved))return;
        var a=e.Display.DisplayPipelineAttributes;a.LockedObjectUsage=saved.Usage;a.LockedColor=saved.Color;a.LockedObjectTransparency=saved.Transparency;a.GhostLockedObjects=saved.Ghost;a.LockedObjectsDrawBehindOthers=saved.Behind;a.LayersFollowLockUsage=saved.Layers;
        if(stack.Count==0)lockStyles.Remove(e.Viewport.Id);
    }
    protected override void PreDrawObject(DrawObjectEventArgs e){if(PlantService.IsPlant(e.RhinoObject))e.DrawObject=false;}
    protected override void CalculateBoundingBox(CalculateBoundingBoxEventArgs e)
    {
        if(PlantService.Suppress)return;
        foreach(var entry in PlantService.NativeDrawables(e.RhinoDoc,e.Viewport))
        {
            var p=entry.Billboard;double r=Math.Max(p.Width,p.Height);var a=new Point3d(p.Anchor.X,p.Anchor.Y,p.Anchor.Z);var d=new Vector3d(r,r,r);e.IncludeBoundingBox(new(a-d,a+d));
        }
    }
    protected override void CalculateBoundingBoxZoomExtents(CalculateBoundingBoxEventArgs e)=>CalculateBoundingBox(e);
    protected override void PostDrawObjects(DrawEventArgs e)
    {
        RestoreLockStyle(e);
        if(PlantService.Suppress)return;var camera=PlantService.Camera(e.Viewport);var settings=PlantService.Settings;
        foreach(var entry in PlantService.NativeDrawables(e.RhinoDoc,e.Viewport).OrderByDescending(o=>(o.Billboard.Anchor-camera.Origin).Length))
        {
            try
            {
                var obj=entry.Object;var p=entry.Billboard;string row=p.Id[(p.Id.IndexOf('/')+1)..];
                if(PlantEditing.Moving(e.RhinoDoc.RuntimeSerialNumber,obj.Id,row))continue;
                var geometry=GetPreview(p,entry.Path,e.Viewport,camera,settings,out _);
                bool context=PlantEditing.IsActive(e.RhinoDoc.RuntimeSerialNumber)&&PlantEditing.Group!=obj.Id;
                bool selected=PlantEditing.Selected(e.RhinoDoc.RuntimeSerialNumber,obj.Id,row);
                DrawEntry(e.Display,e.Viewport,camera,settings,entry,geometry,context,selected,false);
            }
            catch(Exception ex){System.Diagnostics.Debug.WriteLine("SceneFlow plant: "+ex.Message);}
        }
    }
    internal void Release(){EndDrag();foreach(var p in previews.Values)p.Dispose();previews.Clear();foreach(var m in contextMaterials)m.Dispose();lockStyles.Clear();}
    protected override void DrawForeground(DrawEventArgs e)
    {
        if(!PlantService.Suppress)
        {
            var camera=PlantService.Camera(e.Viewport);var settings=PlantService.Settings;
            foreach(var entry in PlantService.NativeDrawables(e.RhinoDoc,e.Viewport))
            {
                var obj=entry.Object;string row=entry.Billboard.Id[(entry.Billboard.Id.IndexOf('/')+1)..];
                if(PlantEditing.Moving(e.RhinoDoc.RuntimeSerialNumber,obj.Id,row))continue;
                bool editing=PlantEditing.IsEditing(e.RhinoDoc.RuntimeSerialNumber,obj.Id),selected=PlantEditing.Selected(e.RhinoDoc.RuntimeSerialNumber,obj.Id,row);
                if(PlantEditing.IsActive(e.RhinoDoc.RuntimeSerialNumber)&&!editing||!selected&&obj.IsSelected(false)==0&&!editing)continue;
                try
                {
                    var p=entry.Billboard;var axes=p.Axes(camera,settings);var x=axes.Right*(p.Width*(p.Mirror?-1:1));var y=axes.Up*p.Height;
                    var origin=p.Anchor-x*p.AnchorU-y*p.AnchorV+camera.Back*(Math.Max(p.Width,p.Height)*1e-5);var normal=axes.Right.Cross(axes.Up);
                    var transform=Transform.Identity;transform.M00=x.X;transform.M10=x.Y;transform.M20=x.Z;transform.M01=y.X;transform.M11=y.Y;transform.M21=y.Z;transform.M02=normal.X;transform.M12=normal.Y;transform.M22=normal.Z;transform.M03=origin.X;transform.M13=origin.Y;transform.M23=origin.Z;
                    var geometry=GetPreview(p,entry.Path,e.Viewport,camera,settings,out _);e.Display.PushModelTransform(transform);
                    try{DrawOutline(e.Display,geometry,selected,entry.Manual);}finally{e.Display.PopModelTransform();}
                }
                catch(Exception ex){System.Diagnostics.Debug.WriteLine("SceneFlow plant outline: "+ex.Message);}
            }
        }
        if(PlantEditing.IsActive(e.RhinoDoc.RuntimeSerialNumber))e.Display.Draw2dText("植物隔离编辑 · 外部灰显并锁定 · 双击空白完成退出 · 属性面板：取消",System.Drawing.Color.SeaGreen,new Point2d(16,32),false,14);
    }
}
