using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Rhino;
using Rhino.Display;
using Rhino.DocObjects;
using Rhino.Geometry;
using RhinoSceneFlow.Core;

namespace RhinoSceneFlow.Plugin;

public sealed record WorkbenchPlan(ViewExportRow View,string Path,bool Overwrite);

public static class WorkbenchService
{
    public static void Activate(RhinoDoc doc,ViewExportRow row)
    {
        NamedViewExportService.RequireActive(doc);using var view=Find(doc,row.Id);
        SeasonalMaterials.ApplyLive(doc,row.PreviewSeason);
        if(!doc.Views.ActiveView.ActiveViewport.SetViewProjection(view.Viewport,true))throw new InvalidOperationException("无法激活视图。");
        doc.Views.ActiveView.ActiveViewport.DisplayMode=Modes().First(m=>m.Id==row.Mode);var p=PluginPreferences.Load();p.Season=row.PreviewSeason;PluginPreferences.Save(p);doc.Views.Redraw();
    }
    private static string SeasonalSignature(RhinoDoc doc,ViewExportRow row,string season)
    {
        var pieces=new List<string>();var materials=new HashSet<Guid>();
        bool plants=row.Layers.Any(l=>l.Enabled&&(l.Kind is "plants" or "depth" or "display"||(l.Kind is "shadow" or "lighting")&&row.PlantShadows));
        bool textures=row.Layers.Any(l=>l.Enabled&&(l.Kind is "texture" or "display"||l.Kind=="color"&&l.ColorSource=="material"));
        if(plants)
        {
            using var vp=new RhinoViewport();vp.Size=new(row.Width,row.Height);ApplyCamera(doc,row,vp,row.Width,row.Height);var camera=PlantService.Camera(vp);var settings=PlantService.Settings;
            foreach(var obj in PlantService.Visible(doc,doc.Views.ActiveView.ActiveViewport))
            {
                PlantBillboard[] entries;
                if(PlantGroups.IsGroup(obj)){PlantGroups.RequireReady(doc,obj);entries=PlantGroups.Drawables(doc,obj).Select(e=>e.Billboard).ToArray();}
                else entries=[PlantService.Billboard(doc,obj) with{AssetId=PlantService.Read(obj)!.Asset}];
                foreach(var p in entries)
                {
                    if(p.Kind!="plant")continue;
                    var asset=PlantService.Library.Get(p.AssetId);string effective=Seasons.Effective(asset,season);bool plan=(settings.Mode=="plan"||settings.Mode=="auto"&&PlantBillboard.Elevation(camera,p.Anchor)>=settings.PlanAngle)&&(Seasons.Has(asset,effective,true)||Seasons.Has(asset,"summer",true));
                    pieces.Add(p.Id+":"+(plan?"plan:":"elevation:")+asset.Sha256[Seasons.Slot(asset,season,plan)]);
                    if(plan)pieces.Add(asset.Seasonal.Variants[Seasons.Has(asset,effective,true)?effective:"summer"].CrownWidthMeters.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                    else {var v=asset.Seasonal.Variants.GetValueOrDefault(Seasons.Has(asset,effective)?effective:"summer");pieces.Add($"{v?.ElevationWidthMeters:R}:{v?.AnchorU:R}");}
                }
            }
        }
        if(!textures)return string.Join("|",pieces);
        foreach(var obj in doc.Objects.GetObjectList(new ObjectEnumeratorSettings{NormalObjects=true,LockedObjects=true,HiddenObjects=false}))
        {
            string? binding=obj.Attributes.MaterialSource==ObjectMaterialSource.MaterialFromLayer?doc.Layers[obj.Attributes.LayerIndex].GetUserString(MaterialService.BindingKey):obj.Attributes.GetUserString(MaterialService.BindingKey);
            if(binding!=null)materials.Add(MaterialService.Deserialize<MaterialBinding>(binding).Asset);
        }
        void Add(MaterialLibrary library,Guid id,bool plant)
        {
            var a=library.Get(id);string slot=Seasons.Slot(a,season);pieces.Add(id+":"+a.Sha256[slot]);
            if(plant){slot=Seasons.Slot(a,season,true);pieces.Add(id+":plan:"+a.Sha256[slot]);}
        }
        foreach(var id in materials.Order())Add(MaterialService.Library,id,false);
        return string.Join("|",pieces);
    }
    private static string ViewName(RhinoDoc doc,string name,Guid? except=null)
    {
        name=name?.Trim()??"";if(name.Length==0||name.Length>200)throw new ArgumentException("视图名称需为 1–200 个字符。");
        if(NamedViewExportService.List(doc).Any(v=>v.Id!=except&&v.Name.Equals(name,StringComparison.OrdinalIgnoreCase)))throw new ArgumentException("已存在同名的已命名视图，请换一个名称。");return name;
    }
    public static Guid CreateNamedView(RhinoDoc doc,string? name=null)
    {
        NamedViewExportService.RequireActive(doc);if(ExportPanelController.Find(doc.RuntimeSerialNumber)?.IsExporting==true)throw new InvalidOperationException("正在导出。");
        if(name==null){var names=NamedViewExportService.List(doc).Select(v=>v.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);int n=1;while(names.Contains($"视图 {n:000}"))n++;name=$"视图 {n:000}";}
        name=ViewName(doc,name);uint undo=doc.BeginUndoRecord("创建已命名视图");
        try{int index=doc.NamedViews.Add(name,doc.Views.ActiveView.ActiveViewport.Id);if(index<0)throw new InvalidOperationException("无法创建已命名视图。");doc.Modified=true;using var saved=doc.NamedViews[index];NamedViewUndo.Created(doc,saved.NamedViewId);ExportPanelController.Find(doc.RuntimeSerialNumber)?.RefreshNamedViews();return saved.NamedViewId;}
        finally{if(undo!=0)doc.EndUndoRecord(undo);}
    }
    public static void RenameNamedView(RhinoDoc doc,Guid id,string name)
    {
        NamedViewExportService.RequireActive(doc);if(ExportPanelController.Find(doc.RuntimeSerialNumber)?.IsExporting==true)throw new InvalidOperationException("正在导出。");name=ViewName(doc,name,id);
        for(int i=0;i<doc.NamedViews.Count;i++)
        {
            using var view=doc.NamedViews[i];if(view.NamedViewId!=id)continue;if(view.Name==name)return;
            string old=view.Name;uint undo=doc.BeginUndoRecord("重命名已命名视图");try{if(!doc.NamedViews.Rename(i,name))throw new InvalidOperationException("Rhino 未能重命名视图。");NamedViewUndo.Renamed(doc,id,old,name);doc.Modified=true;}finally{if(undo!=0)doc.EndUndoRecord(undo);}return;
        }
        throw new ArgumentException("已命名视图已删除，请刷新。");
    }
    public static ViewExportRow[] Settings(RhinoDoc doc)
    {
        NamedViewExportService.RequireActive(doc);
        var current=ExportPanelController.Find(doc.RuntimeSerialNumber)?.Views.ToArray()??WorkbenchStore.Load(doc);
        var old=current.GroupBy(r=>r.Id).ToDictionary(g=>g.Key,g=>g.First());
        return NamedViewExportService.List(doc).Select(v=>{var r=old.GetValueOrDefault(v.Id)?.Copy()??new(){Id=v.Id,Width=v.Width,Height=v.Height};r.Name=v.Name;r.InitializePlants();return r;}).ToArray();
    }
    public static void Configure(RhinoDoc doc,ViewExportRow row)
    {
        if(ExportPanelController.Find(doc.RuntimeSerialNumber)?.IsExporting==true)throw new InvalidOperationException("正在导出，请完成或取消后修改配置。");
        row.Validate();using var view=Find(doc,row.Id);row.Name=view.Name;
        var rows=Settings(doc);int index=Array.FindIndex(rows,r=>r.Id==row.Id);if(index<0)throw new ArgumentException("视图不存在。");
        rows[index]=row.Copy();WorkbenchStore.Save(doc,rows);ExportPanelController.Find(doc.RuntimeSerialNumber)?.SetView(row);
    }
    public static DisplayModeDescription[] Modes()=>DisplayModeDescription.GetDisplayModes().Where(m=>m.EnglishName!="Raytraced").ToArray();
    internal static ViewInfo Find(RhinoDoc doc,Guid id)
    {
        for(int i=0;i<doc.NamedViews.Count;i++){var v=doc.NamedViews[i];if(v.NamedViewId==id)return v;v.Dispose();}
        throw new ArgumentException("Named View 已删除，请刷新列表。");
    }
    public static void ApplyCamera(RhinoDoc doc,ViewExportRow row,RhinoViewport viewport,int width,int height)
    {
        using var named=Find(doc,row.Id);using var info=new ViewportInfo(named.Viewport);
        if(named.ClippingPlanesIds.Length>0)throw new NotSupportedException("暂不支持关联裁剪平面的 Named View。");
        info.ScreenPort=new(0,0,width,height);info.FrustumAspect=(double)width/height;
        if(!viewport.SetViewProjection(info,true))throw new InvalidOperationException("无法设置 Named View 相机。");
        var c=row.Camera;
        if(c.Yaw==0&&c.Pitch==0&&c.Zoom==1&&c.PanX==0&&c.PanY==0&&c.PanZ==0)return;
        // CameraTarget on a borrowed view and on a standalone viewport can differ.
        // Derive one orbit pivot from the saved Named View, never from the host view.
        var position=info.CameraLocation;var up=info.CameraUp;var axis=info.CameraDirection;axis.Unitize();
        var savedTarget=info.TargetPoint;
        double distance=savedTarget.IsValid?(savedTarget-position)*axis:double.NaN;
        if(!double.IsFinite(distance)||distance<=1e-8)
        {var box=doc.Objects.BoundingBoxVisible;distance=box.IsValid?(box.Center-position)*axis:100;if(distance<=1e-8)distance=100;}
        var target=position+axis*distance;
        var offset=new Vector3d(c.PanX,c.PanY,c.PanZ);target+=offset;position+=offset;
        var yaw=Transform.Rotation(c.Yaw*Math.PI/180,Vector3d.ZAxis,target);position.Transform(yaw);up.Transform(yaw);
        var direction=target-position;var right=Vector3d.CrossProduct(direction,up);right.Unitize();
        var pitch=Transform.Rotation(c.Pitch*Math.PI/180,right,target);position.Transform(pitch);up.Transform(pitch);
        viewport.SetCameraLocations(target,position);
        using(var adjusted=new ViewportInfo(viewport)){adjusted.SetCameraUp(up);viewport.SetViewProjection(adjusted,true);}
        if(Math.Abs(c.Zoom-1)>1e-12)
        {
            using var zoomed=new ViewportInfo(viewport);
            viewport.GetFrustum(out double l,out double r,out double b,out double t,out double n,out double f);
            zoomed.SetFrustum(l/c.Zoom,r/c.Zoom,b/c.Zoom,t/c.Zoom,n,f);viewport.SetViewProjection(zoomed,true);
        }
    }
    public static WorkbenchPlan[] Plan(RhinoDoc doc,IEnumerable<ViewExportRow> source,string directory,Func<string,FileCollision> collision)
    {
        PlantEditing.RequireFinished(doc);
        NamedViewExportService.RequireActive(doc);var rows=source.Where(v=>v.Included).Select(v=>v.Copy()).ToArray();
        if(rows.Length==0)throw new ArgumentException("请勾选需要导出的视图。");
        if(!Path.IsPathFullyQualified(directory))throw new ArgumentException("请选择绝对路径的输出文件夹。");
        if(rows.Select(r=>r.Id).Distinct().Count()!=rows.Length)throw new ArgumentException("视图不能重复。");
        // Every view is checked before collision prompts or pixel capture.
        foreach(var row in rows)
        {
            row.Validate();using var saved=Find(doc,row.Id);
            if(saved.ClippingPlanesIds.Length>0)throw new NotSupportedException("暂不支持关联裁剪平面的视图。");
            row.Name=saved.Name;
            if((long)row.Width*row.Height*4*(row.Layers.Count(l=>l.Enabled)+1)>1_990_000_000)throw new ArgumentException("预计 PSD 超过 2 GB，请减少尺寸或图层。");
        }
        var reserved=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return rows.SelectMany(row=>(row.FollowPreviewSeason?new[]{row.PreviewSeason}:row.ExportSeasons).GroupBy(s=>SeasonalSignature(doc,row,s)).Select(group=>{var copy=row.Copy();copy.PreviewSeason=group.First();string name=row.Name+"_"+string.Join("_",group.Select(Seasons.Name));var output=OutputNames.Reserve(Path.GetFullPath(directory),name,reserved,collision);return new WorkbenchPlan(copy,output.Path,output.Overwrite);})).ToArray();
    }
    public static System.Drawing.Bitmap Preview(RhinoDoc doc,ViewExportRow row,int longest=360)
    {
        NamedViewExportService.RequireActive(doc);
        if(row.Width<64||row.Height<64)throw new ArgumentException("宽高至少 64 像素。");
        double scale=(double)longest/Math.Max(row.Width,row.Height);
        int w=Math.Max(1,(int)Math.Round(row.Width*scale)),h=Math.Max(1,(int)Math.Round(row.Height*scale));
        using var scope=new CaptureScope(doc,row,row.Width,row.Height);
        return scope.Capture(row.Mode,w,h);
    }
    public static void WriteBack(RhinoDoc doc,ViewExportRow row)
    {
        NamedViewExportService.RequireActive(doc);using var viewport=new RhinoViewport();
        viewport.Size=new(row.Width,row.Height);ApplyCamera(doc,row,viewport,row.Width,row.Height);
        using var view=new ViewInfo(viewport){Name=row.Name};
        int index=doc.NamedViews.Add(view);if(index<0)throw new InvalidOperationException("无法写回 Named View。");
        using var saved=doc.NamedViews[index];row.Id=saved.NamedViewId;row.Camera=new();
    }
    internal static PreparedWorkbench Prepare(RhinoDoc doc,WorkbenchPlan plan,CancellationToken token)
    {
        NamedViewExportService.RequireActive(doc);plan.View.Validate();
        foreach(var o in doc.Objects.GetObjectList(ObjectType.ClipPlane))
            if(o.Geometry is ClippingPlaneSurface cp&&cp.ViewportIds().Contains(doc.Views.ActiveView.ActiveViewport.Id))throw new NotSupportedException("当前模型视图关联裁剪平面。");
        var prepared=new PreparedWorkbench(plan);
        try
        {
            token.ThrowIfCancellationRequested();var row=plan.View;using var sceneSeason=new SeasonalScope(row.PreviewSeason);
            using(var scope=new CaptureScope(doc,row,row.Width,row.Height))
            {
                prepared.Light=scope.ToSun;
                prepared.SunActive=scope.SunActive;
                foreach(var mode in Modes())prepared.ModeNames[mode.Id]=mode.LocalName;
                foreach(var layer in row.Layers.Where(l=>l.Enabled&&l.Kind=="display").DistinctBy(l=>l.Mode))
                {
                    token.ThrowIfCancellationRequested();
                    var image=new DiskPassImage(prepared.Staging,row.Width,row.Height,[new("Display",new(0,0,0))],true);
                    prepared.Display.Add(layer.Mode,image);
#if SCENEFLOW_MAC
                    // Native Rhino captures wrap an NSImage. The macOS drawing shim cannot LockBits on that wrapper.
                    string capturePath=Path.Combine(prepared.Staging,"native-capture.png");
                    try
                    {
                        using(var bitmap=scope.Capture(layer.Mode,row.Width,row.Height,false))bitmap.Save(capturePath,ImageFormat.Png);
                        token.ThrowIfCancellationRequested();
                        var capture=RasterFile.Read(capturePath,8192);
                        if(capture.Width!=row.Width||capture.Height!=row.Height)
                            throw new InvalidDataException("Rhino 捕获的像素尺寸与导出设置不符。");
                        int stride=capture.Width*4;
                        for(int y=0;y<capture.Height;y++)
                        {
                            token.ThrowIfCancellationRequested();
                            image.WriteRgbaRow(y,0,capture.Pixels.AsSpan(y*stride,stride));
                        }
                    }
                    finally{File.Delete(capturePath);}
#else
                    using var bitmap=scope.Capture(layer.Mode,row.Width,row.Height,false);
                    var bits=bitmap.LockBits(new(0,0,bitmap.Width,bitmap.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                    try
                    {
                        var bgra=new byte[bitmap.Width*4];var rgba=new byte[bgra.Length];
                        for(int y=0;y<bitmap.Height;y++)
                        {
                            token.ThrowIfCancellationRequested();Marshal.Copy(bits.Scan0+y*bits.Stride,bgra,0,bgra.Length);
                            for(int x=0;x<bitmap.Width;x++){rgba[x*4]=bgra[x*4+2];rgba[x*4+1]=bgra[x*4+1];rgba[x*4+2]=bgra[x*4];rgba[x*4+3]=bgra[x*4+3];}
                            image.WriteRgbaRow(y,0,rgba);
                        }
                    }
                    finally{bitmap.UnlockBits(bits);}
#endif
                }
            }
            if(row.Layers.Any(l=>l.Enabled&&l.Kind is "material" or "shadow" or "texture" or "plants" or "color" or "depth" or "emission" or "lighting"))
            {
                prepared.Viewport=new RhinoViewport();prepared.Viewport.Size=new(row.Width,row.Height);ApplyCamera(doc,row,prepared.Viewport,row.Width,row.Height);
                if(row.Layers.Any(l=>l.Enabled&&l.Kind=="texture"))prepared.Textures=new(doc);
                if(row.Layers.Any(l=>l.Enabled&&l.Kind=="emission"))prepared.Emission=new(doc,emissionOnly:true);
                foreach(string source in row.Layers.Where(l=>l.Enabled&&l.Kind=="color").Select(l=>l.ColorSource).Distinct())prepared.ColorScenes.Add(source,source=="material"&&prepared.Textures!=null?prepared.Textures:new(doc,true,source=="layer"));
                prepared.Reader=new(doc,prepared.Viewport,token,true,row.Layers.Any(l=>l.Enabled&&l.Kind=="shadow")){VisibilityViewport=doc.Views.ActiveView.ActiveViewport,TextureBuilder=prepared.Textures,ColorBuilders=prepared.ColorScenes.Values.Where(b=>b!=prepared.Textures).Concat(prepared.Emission==null?Array.Empty<TextureSceneBuilder>():new[]{prepared.Emission}).ToArray()};
                prepared.Triangles=prepared.Reader.Read().ToArray();
                if(row.Layers.Any(l=>l.Enabled&&l.Kind is "lighting" or "shadow"))prepared.DocumentLights=NativeLightSnapshot.Read(doc,prepared.Reader.Camera);
                if(row.Layers.Any(l=>l.Enabled&&(l.Kind is "plants" or "depth"||(l.Kind is "shadow" or "lighting")&&row.PlantShadows))){using var season=new SeasonalScope(row.PreviewSeason);prepared.Plants=PlantService.Snapshot(doc,prepared.Viewport,doc.Views.ActiveView.ActiveViewport);prepared.PlantSettings=PlantService.Settings;}
                prepared.Shadow=new(prepared.Light,new(90,90,90),true,Math.Max(doc.ModelAbsoluteTolerance*.001,1e-7));
            }
            return prepared;
        }
        catch{prepared.Dispose();throw;}
    }
    public static BatchReport Export(RhinoDoc doc,WorkbenchPlan[] plan,CancellationToken token=default)
    {
        PlantEditing.RequireFinished(doc);
        var results=new List<BatchFileResult>();
        foreach(var item in plan)
        {
            try{token.ThrowIfCancellationRequested();using var prepared=Prepare(doc,item,token);results.Add(prepared.Write(token));}
            catch(OperationCanceledException){return new(results.ToArray(),true);}
            catch(Exception ex){results.Add(new(item.View.Id,item.View.Name,item.Path,false,item.View.Width,item.View.Height,0,0,ex.Message));}
        }
        return new(results.ToArray(),false);
    }
}

/// <summary>One existing model view is borrowed on the UI thread, always restored.</summary>
internal sealed class CaptureScope : IDisposable
{
    private readonly SeasonalScope seasonal;
    private SeasonalMaterials? materialSeason;
    private readonly RhinoDoc doc;
    private readonly RhinoView view;
    private readonly ViewportInfo saved;
    private readonly DisplayModeDescription mode;
    private readonly string name;
    private readonly bool modified,redraw,grid,axes,worldAxes;
    private Rhino.Render.RenderSettings? render;
    public Vec3 ToSun{get;private set;}
    public bool SunActive{get;private set;}
    public CaptureScope(RhinoDoc doc,ViewExportRow row,int width,int height)
    {
        seasonal=new(row.PreviewSeason);
        this.doc=doc;view=doc.Views.ActiveView;var vp=view.ActiveViewport;saved=new(vp);mode=vp.DisplayMode;name=vp.Name;
        modified=doc.Modified;redraw=doc.Views.RedrawEnabled;grid=vp.ConstructionGridVisible;axes=vp.ConstructionAxesVisible;worldAxes=vp.WorldAxesVisible;
        try
        {
            materialSeason=new SeasonalMaterials(doc,row.PreviewSeason);
            doc.Views.RedrawEnabled=false;WorkbenchService.ApplyCamera(doc,row,vp,width,height);
            vp.ConstructionGridVisible=vp.ConstructionAxesVisible=vp.WorldAxesVisible=false;
            if(!row.Sun.UseDocument)
            {
                render=doc.RenderSettings.Duplicate();var sun=doc.RenderSettings.Sun;
                sun.BeginChange(Rhino.Render.RenderContent.ChangeContexts.Program);
                try{sun.ManualControlOn=true;sun.Azimuth=row.Sun.Azimuth;sun.Altitude=row.Sun.Altitude;sun.Enabled=true;}
                finally{sun.EndChange();}
            }
            var s=doc.RenderSettings.Sun;var d=s.Vector;
            SunActive=s.Enabled&&d.IsValid&&d.Length>0&&d.Z<0;
            ToSun=SunActive?new Vec3(-d.X,-d.Y,-d.Z).Unit:new Vec3(-1,-1,2).Unit;
        }
        catch{Dispose();throw;}
    }
    public System.Drawing.Bitmap Capture(Guid modeId,int width,int height,bool includePlants=true)
    {
        var display=WorkbenchService.Modes().FirstOrDefault(m=>m.Id==modeId)??throw new ArgumentException("显示模式已删除或不支持捕获。");
        var attributes=display.DisplayAttributes;bool highlights=attributes.IgnoreHighlights;
        bool suppressed=PlantService.Suppress;
        try{PlantService.Suppress=!includePlants;attributes.IgnoreHighlights=true;return view.CaptureToBitmap(new System.Drawing.Size(width,height),attributes)??throw new InvalidOperationException("Rhino 无法捕获该显示模式。");}
        finally{PlantService.Suppress=suppressed;attributes.IgnoreHighlights=highlights;}
    }
    public void Dispose()
    {
        try{materialSeason?.Dispose();}
        finally
        {
            materialSeason=null;seasonal.Dispose();
            try
            {
                var vp=view.ActiveViewport;vp.SetViewProjection(saved,true);vp.DisplayMode=mode;vp.Name=name;
                vp.ConstructionGridVisible=grid;vp.ConstructionAxesVisible=axes;vp.WorldAxesVisible=worldAxes;
                if(render is not null){doc.RenderSettings=render;render.Dispose();render=null;}
            }
            finally{doc.Modified=modified;doc.Views.RedrawEnabled=redraw;saved.Dispose();}
        }
    }
}

internal sealed class PreparedWorkbench(WorkbenchPlan plan) : IDisposable
{
    private readonly Stopwatch watch=Stopwatch.StartNew();
    internal readonly string Staging=Directory.CreateTempSubdirectory("RhinoSceneFlow-").FullName;
    internal readonly Dictionary<Guid,DiskPassImage> Display=[];
    internal readonly Dictionary<Guid,string> ModeNames=[];
    internal RhinoViewport? Viewport;
    internal SceneReader? Reader;
    internal TextureSceneBuilder? Textures;
    internal TextureSceneBuilder? Emission;
    private readonly Dictionary<string,SparseRgbImage> emissionPasses=[],glowPasses=[];
    internal readonly Dictionary<string,TextureSceneBuilder> ColorScenes=[];
    private readonly Dictionary<string,SparseRgbImage> texturePasses=[];
    private readonly Dictionary<(string Source,string Grouping),SparseRgbImage> colorPasses=[];
    internal Triangle[] Triangles=[];
    internal ShadowSettings? Shadow;
    internal Vec3 Light;
    internal bool SunActive;
    internal NativeLightSnapshot DocumentLights=new(false,[]);
    internal PlantBillboard[] Plants=[];
    internal BillboardSettings PlantSettings=new();
    private readonly Dictionary<string,SparseRgbImage> plantPasses=[];
    private readonly List<DiskPassImage> staged=[];
    public BatchFileResult Write(CancellationToken token)
    {
        var row=plan.View;int w=row.Width,h=row.Height;
        using var depth=row.Layers.Any(l=>l.Enabled&&l.Kind=="depth")?new DepthPassBuilder(Staging,w,h):null;
        DiskPassImage? material=null,shadow=null,plantShadow=null,lighting=null;
        bool separate=row.SeparatePlantShadows&&row.PlantShadows&&row.Layers.Any(l=>l.Enabled&&l.Kind=="plants");
        if(row.Layers.Any(l=>l.Enabled&&l.Kind=="material")){material=new(Staging,w,h,Reader!.Groups);staged.Add(material);}
        if(row.Layers.Any(l=>l.Enabled&&l.Kind=="shadow")){shadow=new(Staging,w,h,[new("Shadow",new(90,90,90))]);staged.Add(shadow);}
        if(shadow!=null&&separate){plantShadow=new(Staging,w,h,[new("植物阴影",new(90,90,90))]);staged.Add(plantShadow);}
        if(row.Layers.Any(l=>l.Enabled&&l.Kind=="lighting")){lighting=new(Staging,w,h,[new("Rhino Lights",new(0,0,0))],true);staged.Add(lighting);}
        bool sunShadows=shadow!=null&&(SunActive||!DocumentLights.HasDocumentLights);
        var direct=DocumentLights.Active.Length>0&&(shadow!=null||lighting!=null)
            ?new SceneLighting.Renderer(DocumentLights.Active,Reader!.WorldTriangles,Reader.Camera.Origin,Shadow!.Bias,token):null;
        if(Textures!=null)foreach(string grouping in row.Layers.Where(l=>l.Enabled&&l.Kind=="texture").Select(l=>l.TextureGrouping).Distinct())
        {
            var empty=TexturedRasterizer.Render(1,1,Reader!.Camera,Textures.Surfaces,Textures.Objects,Array.Empty<TextureTriangle>());
            texturePasses.Add(grouping,new(Staging,w,h,empty.Grouped(grouping).Groups));
        }
        foreach(var l in row.Layers.Where(l=>l.Enabled&&l.Kind=="color").DistinctBy(l=>(l.ColorSource,l.TextureGrouping)))
        {
            var scene=ColorScenes[l.ColorSource];var empty=TexturedRasterizer.Render(1,1,Reader!.Camera,scene.Surfaces,scene.Objects,Array.Empty<TextureTriangle>());
            colorPasses.Add((l.ColorSource,l.TextureGrouping),new(Staging,w,h,empty.Grouped(l.TextureGrouping).Groups));
        }
        if(Emission!=null)foreach(var grouping in row.Layers.Where(l=>l.Enabled&&l.Kind=="emission").Select(l=>l.TextureGrouping).Distinct())
        {
            var empty=TexturedRasterizer.Render(1,1,Reader!.Camera,Emission.Surfaces,Emission.Objects,Array.Empty<TextureTriangle>()).Grouped(grouping,true);
            emissionPasses.Add(grouping,new(Staging,w,h,empty.Groups));
            if(row.Layers.Any(l=>l.Enabled&&l.Kind=="emission"&&l.TextureGrouping==grouping&&l.Glow))glowPasses.Add(grouping,new(Staging,w,h,empty.Groups));
        }
        foreach(string grouping in row.Layers.Where(l=>l.Enabled&&l.Kind=="plants").Select(l=>l.PlantGrouping).Distinct())plantPasses.Add(grouping,new(Staging,w,h,PlantRasterizer.Layout(Plants,grouping,Reader!.Camera).Groups));
        var occluders=depth!=null||plantPasses.Count>0||shadow!=null&&row.PlantShadows&&Plants.Length>0?new PlantOccluders(Reader!.WorldTriangles,Reader.Camera.Origin,token):null;
        if(material is not null||shadow is not null||lighting is not null||texturePasses.Count>0||plantPasses.Count>0||colorPasses.Count>0||emissionPasses.Count>0||depth!=null)
        {
            var camera=Reader!.Camera;var world=Reader.WorldTriangles;const int tileSize=1024;
            for(int top=0;top<h;top+=tileSize)for(int left=0;left<w;left+=tileSize)
            {
                token.ThrowIfCancellationRequested();int tw=Math.Min(tileSize,w-left),th=Math.Min(tileSize,h-top);
                int x0=Math.Max(0,left-2),y0=Math.Max(0,top-2),x1=Math.Min(w,left+tw+2),y1=Math.Min(h,top+th+2);
                int rw=x1-x0,rh=y1-y0;
                var exact=camera with{Left=camera.Left+(camera.RightEdge-camera.Left)*left/w,RightEdge=camera.Left+(camera.RightEdge-camera.Left)*(left+tw)/w,Top=camera.Top-(camera.Top-camera.Bottom)*top/h,Bottom=camera.Top-(camera.Top-camera.Bottom)*(top+th)/h};
                if(depth!=null)depth.WriteTile(left,top,DepthRenderer.Render(tw,th,exact,occluders!,Plants,PlantSettings,token),token);
                foreach(var (source,scene) in ColorScenes)
                {
                    var samples=TexturedRasterizer.Render(tw,th,exact,scene.Surfaces,scene.Objects,scene.Triangles,token,true);
                    foreach(var (key,pass) in colorPasses.Where(p=>p.Key.Source==source))pass.WriteTile(left,top,samples.Grouped(key.Grouping),token);
                }
                var tile=camera with{Left=camera.Left+(camera.RightEdge-camera.Left)*x0/w,RightEdge=camera.Left+(camera.RightEdge-camera.Left)*x1/w,
                    Top=camera.Top-(camera.Top-camera.Bottom)*y0/h,Bottom=camera.Top-(camera.Top-camera.Bottom)*y1/h};
                var lightTile=direct?.Render(tw,th,exact,row.PlantShadows?Plants:[],PlantSettings,shadow!=null,token);
                if(lighting!=null&&lightTile.HasValue)
                    for(int y=0;y<th;y++)
                    {
                        token.ThrowIfCancellationRequested();
                        lighting.WriteRgbaRow(top+y,left,lightTile.Value.Lighting.AsSpan(y*tw*4,tw*4));
                    }
                if(texturePasses.Count>0)
                {
                    var textureCamera=camera with{Left=camera.Left+(camera.RightEdge-camera.Left)*left/w,RightEdge=camera.Left+(camera.RightEdge-camera.Left)*(left+tw)/w,
                        Top=camera.Top-(camera.Top-camera.Bottom)*top/h,Bottom=camera.Top-(camera.Top-camera.Bottom)*(top+th)/h};
                    var samples=TexturedRasterizer.Render(tw,th,textureCamera,Textures!.Surfaces,Textures.Objects,Textures.Triangles,token);
                    foreach(var (grouping,textureImage) in texturePasses)textureImage.WriteTile(left,top,samples.Grouped(grouping),token);
                }
                if(emissionPasses.Count>0)
                {
                    int radius=Math.Clamp((int)Math.Round(Math.Max(w,h)/600d),2,16),halo=3*radius;
                    int el=Math.Max(0,left-halo),et=Math.Max(0,top-halo),er=Math.Min(w,left+tw+halo),eb=Math.Min(h,top+th+halo);
                    var ec=camera with{Left=camera.Left+(camera.RightEdge-camera.Left)*el/w,RightEdge=camera.Left+(camera.RightEdge-camera.Left)*er/w,Top=camera.Top-(camera.Top-camera.Bottom)*et/h,Bottom=camera.Top-(camera.Top-camera.Bottom)*eb/h};
                    var samples=TexturedRasterizer.Render(er-el,eb-et,ec,Emission!.Surfaces,Emission.Objects,Emission.Triangles,token);
                    foreach(var (grouping,pass) in emissionPasses)
                    {
                        var source=samples.Grouped(grouping,true);pass.WriteTile(left,top,new ImageWindow(source,left-el,top-et,tw,th),token);
                        if(glowPasses.TryGetValue(grouping,out var glow))glow.WriteTile(left,top,new ImageWindow(new EmissionGlow(source,radius,token),left-el,top-et,tw,th),token);
                    }
                }
                if(plantPasses.Count>0)
                {
                    var plantCamera=camera with{Left=camera.Left+(camera.RightEdge-camera.Left)*left/w,RightEdge=camera.Left+(camera.RightEdge-camera.Left)*(left+tw)/w,Top=camera.Top-(camera.Top-camera.Bottom)*top/h,Bottom=camera.Top-(camera.Top-camera.Bottom)*(top+th)/h};
                    foreach(var (grouping,pass) in plantPasses)pass.WriteTile(left,top,PlantRasterizer.Render(tw,th,plantCamera,Plants,PlantSettings,occluders!,grouping,token),token);
                }
                if(material is not null)
                {
                    var triangles=world.Select((t,i)=>new Triangle(tile.Project(t.A),tile.Project(t.B),tile.Project(t.C),Triangles[i].Group));
                    material.WriteTile(left,top,new ImageWindow(FlatRasterizer.Render(rw,rh,Reader.Groups,triangles,token),left-x0,top-y0,tw,th),token);
                }
                if(shadow is not null)
                {
                    IPsdImage? sunMask=null,plantMask=null;
                    if(sunShadows)
                    {
                        var baseMask=ShadowVolumeRenderer.Render(rw,rh,tile,world,Shadow!,token,Reader.Surfaces!.Evaluator(tile,rw,rh,Shadow!));
                        var mask=row.PlantShadows&&Plants.Length>0&&!separate?PlantShadows.Add(baseMask,tile,occluders!,Plants,PlantSettings,Light,token):baseMask;
                        sunMask=new ImageWindow(mask,left-x0,top-y0,tw,th);
                        if(plantShadow!=null&&Plants.Length>0)
                            plantMask=new ImageWindow(PlantShadows.Separate(baseMask,tile,occluders!,Plants,PlantSettings,Light,token),left-x0,top-y0,tw,th);
                        Reader.Surfaces!.ReleaseEvaluators();
                    }
                    if(sunMask!=null||lightTile.HasValue)
                        shadow.WriteTile(left,top,new ShadowMaskTile(tw,th,sunMask,lightTile?.Shadows,separate?null:lightTile?.PlantShadows),token);
                    if(plantShadow!=null&&(plantMask!=null||lightTile is {PlantShadows.Length:>0}))
                        plantShadow.WriteTile(left,top,new ShadowMaskTile(tw,th,plantMask,lightTile?.PlantShadows,null),token);
                }
            }
        }
        depth?.Finish(token);
        var firstPlants=row.Layers.FirstOrDefault(l=>l.Enabled&&l.Kind=="plants");
        bool hasCutouts=Plants.Any(p=>p.Kind!="plant");
        string cutoutFolder=hasCutouts?"Entourage · 配景":"植物";
        string cutoutShadows=hasCutouts?"Entourage shadows":"植物阴影";
        var passes=row.Layers.Where(l=>l.Enabled).Select(l=>
        {
            bool attach=plantShadow!=null&&ReferenceEquals(l,firstPlants);
            IPsdImage PlantImage()
            {
                var foliage=new PlantHierarchy(plantPasses[l.PlantGrouping],l.PlantGrouping,PlantRasterizer.Layout(Plants,l.PlantGrouping,Reader!.Camera).Species);
                if(!attach)return foliage;
                return new ConfiguredStack(new[]{new StyledPass(cutoutFolder,foliage)}.Concat(row.Layers.Where(s=>s.Enabled&&s.Kind=="shadow").Select((s,i)=>new StyledPass(i==0?cutoutShadows:cutoutShadows+" · "+(i+1),plantShadow!,s.Blend,(byte)Math.Round(s.Opacity*255.0/100),Visible:s.Visible))).ToArray());
            }
            IPsdImage EmissionImage()
            {
                IPsdImage source=emissionPasses[l.TextureGrouping];
                if(l.Glow)source=new ConfiguredStack(new StyledPass("Emission sources",source,Folder:l.TextureGrouping!="all"),new StyledPass("Emission glow",glowPasses[l.TextureGrouping],"scrn",Folder:l.TextureGrouping!="all"));
                return l.TextureGrouping=="all"?new CompositeOnlyImage(source,"Emission"):source;
            }
            return new StyledPass(l.Kind switch{"plants"=>cutoutFolder,"texture"=>"材质","material"=>"图层颜色","color"=>l.ColorSource=="layer"?"材质颜色 · 图层颜色":"材质颜色","depth"=>"深度图","emission"=>"Emission · 自发光","lighting"=>"Rhino Lights","shadow"=>"Shadow",_=>ModeNames[l.Mode]},
                l.Kind switch{"plants"=>PlantImage(),"texture"=>texturePasses[l.TextureGrouping],"color"=>colorPasses[(l.ColorSource,l.TextureGrouping)],"material"=>material!,"depth"=>depth!.Image,"emission"=>EmissionImage(),"lighting"=>lighting!,"shadow"=>shadow!,_=>Display[l.Mode]},l.Blend,(byte)Math.Round(l.Opacity*255.0/100),l.Kind is "material" or "plants"||l.Kind is "texture" or "color" or "emission"&&l.TextureGrouping!="all",l.Visible,PassThrough:attach&&l.Blend=="norm");
        }).ToArray();
        var image=new ConfiguredStack(passes);Directory.CreateDirectory(Path.GetDirectoryName(plan.Path)!);
        int count=PsdWriter.Save(plan.Path,image,token,plan.Overwrite,true);
        return new(row.Id,row.Name,plan.Path,true,w,h,count,watch.ElapsedMilliseconds,null);
    }
    public void Dispose()
    {
        foreach(var image in emissionPasses.Values)image.Dispose();foreach(var image in glowPasses.Values)image.Dispose();foreach(var image in colorPasses.Values)image.Dispose();foreach(var image in plantPasses.Values)image.Dispose();foreach(var image in texturePasses.Values)image.Dispose();foreach(var image in staged)image.Dispose();foreach(var image in Display.Values)image.Dispose();
        Reader?.Dispose();Viewport?.Dispose();if(Directory.Exists(Staging))Directory.Delete(Staging,true);
    }
}
