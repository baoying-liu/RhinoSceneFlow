#if !WINDOWS
using System.Text.Json;
using Eto.Forms;
using Rhino.ApplicationSettings;

namespace RhinoSceneFlow.Plugin;

internal sealed class MaterialChatView : Panel
{
    private readonly Func<MaterialChatHost> createHost;
    private readonly UiLabel detail=ToolUi.Note("");
    private readonly UiButton openBrowser=new(),openSettings=new(),retry=new();
    private readonly Panel browserSlot=new();
    private readonly UITimer timer=new(){Interval=1};
    private MaterialChatHost? host;
    private WebView? browser;
    private string? error,appliedAppearance;
    private long failedRevision=-1;
    private DateTime pageDeadline;
    private bool updating,stopped,ready;
    internal string State{get;private set;}="尚未启动";
    internal string? Theme{get;private set;}

    internal MaterialChatView(uint doc,Func<(double,double)> size,Action<Guid> startedJob,Func<bool>? reuse=null,Func<string>? assetKind=null)
    {
        createHost=()=>new(doc,size,startedJob,reuse,assetKind);
        var layout=Ui.Layout();
        layout.AddRow(detail);
        layout.AddRow(openSettings);
        layout.AddRow(retry);
        layout.AddRow(openBrowser);
        layout.Add(browserSlot,true,true);
        Content=layout;
        openBrowser.Click+=async(_,_)=>await OpenInBrowserAsync();
        openSettings.Click+=(_,_)=>SettingsTool.NavigateToConnections();
        retry.Click+=async(_,_)=>{ResetView();await RefreshAsync();};
        timer.Elapsed+=async(_,_)=>await RefreshAsync();
        ShowStatus();
    }

    private static string T(string zh,string en)=>PluginPreferences.Load().ResolvedLanguage=="en"?en:zh;

    internal async Task StartAsync()
    {
        if(stopped)return;
        timer.Start();
        if(!ConnectionService.Checked&&!ConnectionService.Busy)await ConnectionService.CheckAsync();
        await RefreshAsync();
    }

    private void ShowStatus()
    {
        if(stopped)return;
        bool checking=!ConnectionService.Checked||ConnectionService.Busy;
        bool verified=ConnectionService.ChatReady;
        bool available=ready&&verified;
        State=available?"ready":checking||(verified&&error==null)?"verifying":"verification_failed";
        browserSlot.Visible=browser!=null&&(available||(verified&&error==null));
        detail.Visible=!available;
        openSettings.Visible=!checking&&!verified;
        openSettings.Text=T("前往设置","Open Settings");
        retry.Visible=verified&&error!=null;
        retry.Text=T("重试加载对话","Retry loading chat");
        openBrowser.Visible=verified&&(available||error!=null);
        openBrowser.Text=available?T("添加参考图 · 浏览器","Reference images · Browser"):
            T("在浏览器中打开素材对话","Open Asset Chat in Browser");
        detail.Text=available?"":
            checking?T("正在验证运行环境与登录…","Checking the runtime and sign-in…"):
            verified?error??T("正在加载素材对话…","Loading Asset Chat…"):
            ConnectionService.Runtime!="ready"?T("请先运行 macOS/setup-python.sh，然后在设置中重新检测。","Run macOS/setup-python.sh, then check again in Settings."):
            ConnectionService.Auth=="missing"?T("未找到 Codex，请前往设置查看安装与登录方法。","Codex was not found. Open Settings for installation and sign-in."):
            T("请先登录 Codex 的 ChatGPT 帐号，然后在设置中重新检测。","Sign in to Codex with your ChatGPT account, then check again in Settings.");
    }

    private async Task RefreshAsync()
    {
        if(stopped||updating)return;
        updating=true;
        try
        {
            if(!ConnectionService.ChatReady)return;
            if(error!=null&&failedRevision!=ConnectionService.Revision)ResetView();
            if(error!=null)return;
            if(browser==null)
            {
                await EnsureHostAsync();
                if(stopped)return;
                var entry=ChatUrl(true);
                var view=new WebView{BrowserContextMenuEnabled=false};
                view.OpenNewWindow+=(_,e)=>e.Cancel=true;
                view.DocumentLoading+=(_,e)=>
                {
                    if(!e.IsMainFrame||e.Uri.Scheme=="about")return;
                    e.Cancel=e.Uri.Scheme!=entry.Scheme||e.Uri.Host!=entry.Host||
                        e.Uri.Port!=entry.Port||e.Uri.AbsolutePath!=entry.AbsolutePath;
                };
                browser=view;
                browserSlot.Content=view;
                // WKWebView needs a live, sized view to load the ChatKit iframe.
                browserSlot.Visible=true;
                pageDeadline=DateTime.UtcNow.AddSeconds(25);
                view.Url=entry;
                return;
            }
            if(host?.Running!=true)throw new IOException("Asset Chat host exited.");
            var palette=Palette();
            string language=PluginPreferences.Load().ResolvedLanguage;
            string json=JsonSerializer.Serialize(palette),appearance=json+"|"+language;
            string script="window.chatkitState?.ready?'ready':'loading'";
            if(appliedAppearance!=appearance)
                script="typeof window.sceneFlowSetTheme==='function'&&typeof window.sceneFlowSetLanguage==='function'?(window.sceneFlowSetTheme("+json+"),window.sceneFlowSetLanguage("+JsonSerializer.Serialize(language)+"),"+script+"):false";
            if(!ready||appliedAppearance!=appearance)
            {
                // Eto's macOS handler evaluates the script inside a function.
                string result=await browser.ExecuteScriptAsync("return "+script+";");
                if(stopped)return;
                ready=result=="ready";
                if(ready){appliedAppearance=appearance;Theme=palette.colorScheme;}
                else if(DateTime.UtcNow>=pageDeadline)throw new TimeoutException("ChatKit did not become ready.");
            }
        }
        catch(Exception)
        {
            if(!stopped)
            {
                error=T("聊天未能载入 Rhino。可以重试，或在浏览器中继续。","Chat could not load in Rhino. Retry or continue in your browser.");
                failedRevision=ConnectionService.Revision;
            }
        }
        finally
        {
            updating=false;
            ShowStatus();
        }
    }

    private async Task EnsureHostAsync()
    {
        if(host?.Running==true&&!string.IsNullOrEmpty(host.BrowserUrl))return;
        host?.Dispose();
        host=createHost();
        await host.StartAsync();
    }

    private async Task OpenInBrowserAsync()
    {
        if(stopped||updating)return;
        updating=true;
        try
        {
            await EnsureHostAsync();
            if(!stopped)await InstallationContext.OpenBrowserAsync(ChatUrl(false).AbsoluteUri);
        }
        catch(Exception)
        {
            if(!stopped)
            {
                var message=T("无法打开浏览器中的素材对话。","Could not open Asset Chat in the browser.");
                if(ready)Rhino.RhinoApp.WriteLine(message);
                else{error=message;failedRevision=ConnectionService.Revision;}
            }
        }
        finally{updating=false;ShowStatus();}
    }

    private Uri ChatUrl(bool embedded)
    {
        var palette=Palette();
        var url=new UriBuilder(host!.BrowserUrl)
        {
            Query="language="+PluginPreferences.Load().ResolvedLanguage+"&scheme="+palette.colorScheme+
                "&background="+Uri.EscapeDataString(palette.background)+"&foreground="+Uri.EscapeDataString(palette.foreground)+
                "&inputBackground="+Uri.EscapeDataString(palette.inputBackground)
        };
        // Older Rhino 8 Eto/WKWebView builds can crash when cancelling the web file picker.
        if(embedded)url.Query+="&attachments=0";
        return url.Uri;
    }

    private sealed record ChatPalette(string colorScheme,string background,string foreground,string inputBackground);
    private static ChatPalette Palette()
    {
        var preferences=PluginPreferences.Load();
        var background=AppearanceSettings.GetPaintColor(PaintColor.PanelBackground);
        var foreground=AppearanceSettings.GetPaintColor(PaintColor.TextEnabled);
        var input=AppearanceSettings.GetPaintColor(PaintColor.EditBoxBackground);
        bool dark=background.GetBrightness()<0.55f;
        if(preferences.Theme!="rhino")
        {
            dark=preferences.Theme=="dark";
            background=dark?System.Drawing.Color.FromArgb(29,35,32):System.Drawing.Color.FromArgb(241,243,241);
            foreground=dark?System.Drawing.Color.FromArgb(235,239,235):System.Drawing.Color.FromArgb(30,36,30);
            input=dark?System.Drawing.Color.FromArgb(40,48,43):System.Drawing.Color.White;
        }
        static string Hex(System.Drawing.Color c)=>$"#{c.R:X2}{c.G:X2}{c.B:X2}";
        return new(dark?"dark":"light",Hex(background),Hex(foreground),Hex(input));
    }

    private void ResetView()
    {
        ready=false;
        error=appliedAppearance=null;
        browserSlot.Content=null;
        browser?.Dispose();
        browser=null;
    }

    internal void Stop()
    {
        stopped=true;
        timer.Stop();
        host?.Dispose();
        host=null;
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing&&!IsDisposed)
        {
            Stop();
            timer.Dispose();
            ResetView();
            var content=Content;
            Content=null;
            content?.Dispose();
        }
        base.Dispose(disposing);
    }
}
#endif
