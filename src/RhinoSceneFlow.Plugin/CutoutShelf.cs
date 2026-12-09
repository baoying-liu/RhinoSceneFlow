using Eto.Forms;
using Eto.Drawing;
using Rhino;
using Rhino.Input;
using Rhino.Input.Custom;
using RhinoSceneFlow.Core;

namespace RhinoSceneFlow.Plugin;

internal sealed class CutoutShelf : Panel
{
    private readonly uint document;
    private readonly DropDown category=new(), assets=new();
    private readonly UiLabel status=new(){Wrap=WrapMode.Word};
    private readonly UiExpander section;
    private readonly UiButton place;
    private bool binding;

    internal CutoutShelf(uint document)
    {
        this.document=document;
        category.Items.Add(new UiListItem{Key="people",Text="人物"});
        category.Items.Add(new UiListItem{Key="other",Text="其他"});
        category.SelectedKey="people";
        var rows=Ui.Layout();rows.AddRow(category);rows.AddRow(assets);
        place=Ui.Button("在视口中放置",()=>Guard(Place));place.Enabled=false;
        rows.AddRow(ToolUi.Pair(place,Ui.Button("刷新素材",()=>Guard(Refresh))));rows.AddRow(status);
        section=new UiExpander{Header="人物与其他素材库",Content=rows};Content=section;
        section.ExpandedChanged+=(_,_)=>{if(section.Expanded&&!binding)Guard(Refresh);};
        category.SelectedValueChanged+=(_,_)=>{if(!binding)Guard(Refresh);};
        assets.SelectedValueChanged+=(_,_)=>place.Enabled=assets.SelectedIndex>=0;
    }

    private void Guard(Action action)
    {
        try{action();}catch(Exception error){status.Text=error.Message;}
    }

    private void Refresh()
    {
        string? selection=assets.SelectedKey;
        assets.Items.Clear();
        foreach(var asset in PlantService.Cutouts.List().Where(a=>a.Cutout?.Kind==category.SelectedKey))
            assets.Items.Add(new UiListItem{Key=asset.Id.ToString(),Text=CatalogDisplay.Name(asset),IsUserContent=true});
        assets.SelectedKey=selection;
        if(assets.SelectedIndex<0&&assets.Items.Count>0)assets.SelectedIndex=0;
        place.Enabled=assets.SelectedIndex>=0;
        status.Text=place.Enabled?"":"可在对话中描述并生成透明素材。";
    }

    internal void RefreshPresentation(){if(section.Expanded)Guard(Refresh);}

    internal void Select(Guid id)
    {
        var asset=PlantService.Cutouts.Get(id);
        binding=true;
        try{category.SelectedKey=asset.Cutout!.Kind;section.Expanded=true;Refresh();assets.SelectedKey=id.ToString();}
        finally{binding=false;}
    }

    private void Place()
    {
        if(!Guid.TryParse(assets.SelectedKey,out var asset))return;
        var doc=RhinoDoc.FromRuntimeSerialNumber(document)??throw new InvalidOperationException("文档已关闭。");
        NamedViewExportService.RequireActive(doc);
        using var point=new GetPoint();
        point.SetCommandPrompt(WorkspaceAppearance.Text("选择素材底部的位置"));
        if(point.Get()!=GetResult.Point)return;
        PlantService.Place(doc,asset,[point.Point()],mirror:false,cutout:true);
        status.Text="素材已放置 · 可使用 Rhino 撤销";
    }
}
