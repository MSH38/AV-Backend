using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;
using AVSystem.Core.Events;
using AVSystem.Core.Speakers;
using AVSystem.Desktop.ViewModels;

namespace AVSystem.Desktop.Views;

public sealed class SpeakerSourcesView : StackPanel
{
    public SpeakerSourcesView(TimerSourcesController controller, EventCatalogWorkspace? events)
    {
        var content = controller.Speakers;
        var form = new StackPanel { Margin = new(20) };
        Children.Add(EventsDesign.Panel("Dynamic Speaker Information", form));
        void Label(string text) => form.Children.Add(EventsDesign.Gap(EventsDesign.Text(text, 12, 650), 10));
        var notice = EventsDesign.Text(events is null ? "No event service connected. Static Events test mode is disabled." : EventCatalogWorkspace.SafetyNotice, 11, 400, EventsDesign.Muted);
        notice.TextWrapping = TextWrapping.Wrap; form.Children.Add(notice);
        var eventPicker = new ComboBox { DisplayMemberPath = "Name" };
        var speakerPicker = new ComboBox { DisplayMemberPath = "Name" };
        var talkPicker = new ComboBox { DisplayMemberPath = "Title" };
        EventsDesign.StyleCombo(speakerPicker); AutomationProperties.SetName(speakerPicker, "Speaker person");
        EventsDesign.StyleCombo(eventPicker); EventsDesign.StyleCombo(talkPicker);
        AutomationProperties.SetName(eventPicker, "Speaker event"); AutomationProperties.SetName(talkPicker, "Speaker lecture");
        Label("Event"); form.Children.Add(eventPicker); Label("Speaker (optional filter; includes co-speakers)"); form.Children.Add(speakerPicker); Label("Lecture / speaker"); form.Children.Add(talkPicker);
        var selected = EventsDesign.Text("Selected: none", 12); selected.TextWrapping = TextWrapping.Wrap;
        var published = EventsDesign.Text("Published: none", 12); published.TextWrapping = TextWrapping.Wrap;
        form.Children.Add(EventsDesign.Gap(selected, 10)); form.Children.Add(published);
        var feedback = EventsDesign.Text("Browsing never publishes. Publish explicitly; Clear hides public content.", 11, 400, EventsDesign.Muted); feedback.TextWrapping = TextWrapping.Wrap;
        async Task Load()
        {
            if(events is null)return;
            await events.LoadAsync(); eventPicker.ItemsSource = events.Events;
            eventPicker.SelectedItem = controller.SpeakerEvent ?? events.ActiveEvent;
        }
        form.Children.Add(EventsDesign.Gap(EventsDesign.Button("Load speaker events", Load, "outline"), 10));
        eventPicker.SelectionChanged += (_, _) =>
        {
            talkPicker.ItemsSource = null; content.Select(null, null);
            controller.SpeakerEvent = eventPicker.SelectedItem as CatalogEvent;
            speakerPicker.ItemsSource = controller.SpeakerEvent?.Speakers;
            speakerPicker.SelectedItem = null;
            talkPicker.ItemsSource = controller.SpeakerEvent?.Talks;
        };
        speakerPicker.SelectionChanged += (_, _) =>
        {
            controller.SpeakerFilterId = (speakerPicker.SelectedItem as CatalogSpeaker)?.Id;
            talkPicker.ItemsSource = speakerPicker.SelectedItem is CatalogSpeaker person
                ? controller.SpeakerEvent?.Talks.Where(t => t.SpeakerIds.Contains(person.Id)).ToArray()
                : controller.SpeakerEvent?.Talks.ToArray();
            // A shared lecture can stay selected across speaker filters without a lecture SelectionChanged.
            controller.SpeakerTalk = talkPicker.SelectedItem as CatalogTalk;
            content.Select(controller.SpeakerEvent, controller.SpeakerTalk, controller.SpeakerFilterId);
            selected.Text = "Selected: " + (content.Selected is {} speaker ? speaker.Name + " — " + speaker.Lecture : "none");
        };
        talkPicker.SelectionChanged += (_, _) =>
        {
            controller.SpeakerTalk = talkPicker.SelectedItem as CatalogTalk;
            content.Select(controller.SpeakerEvent, controller.SpeakerTalk, (speakerPicker.SelectedItem as CatalogSpeaker)?.Id);
            selected.Text = "Selected: " + (content.Selected is {} s ? s.Name + " — " + s.Lecture : "none");
        };
        if(events != null)
        {
            var rememberedEvent = controller.SpeakerEvent ?? events.ActiveEvent;
            var rememberedTalk = controller.SpeakerTalk;
            var rememberedSpeaker = controller.SpeakerFilterId;
            eventPicker.ItemsSource = events.Events;
            eventPicker.SelectedItem = rememberedEvent;
            speakerPicker.SelectedItem = rememberedEvent?.Speakers.SingleOrDefault(s => s.Id == rememberedSpeaker);
            talkPicker.SelectedItem = rememberedTalk;
        }
        var actions = new WrapPanel { Margin = new(0, 12, 0, 0) };
        var publish = EventsDesign.Button("Publish speaker", () =>
        {
            try { content.Publish(); feedback.Text = "Published explicitly. OBS scenes and timers unchanged."; }
            catch(InvalidOperationException e) { feedback.Text = e.Message; }
            return Task.CompletedTask;
        }, "primary");
        actions.Children.Add(publish);
        actions.Children.Add(EventsDesign.Button("Clear speaker", () => { content.Clear(); return Task.CompletedTask; }, "outline")); form.Children.Add(actions);
        var url = new TextBox { IsReadOnly = true }; AutomationProperties.SetName(url, "Public speaker Browser Source URL");
        Label("Public speaker Browser Source URL"); form.Children.Add(url);
        form.Children.Add(EventsDesign.Gap(EventsDesign.Button("Copy speaker URL", () =>
        {
            try { if(controller.SpeakerUrl.Length>0) { Clipboard.SetText(controller.SpeakerUrl); feedback.Text="Public source URL copied. Keep its read-only capability private."; } else feedback.Text="Start the shared timer sources service above first."; }
            catch(ExternalException) { feedback.Text="Clipboard busy. Copy the URL manually."; }
            return Task.CompletedTask;
        }), 8));
        var current = content.Read().Appearance;
        TextBox Input(string name, string value) { Label(name); var box=new TextBox { Text=value }; AutomationProperties.SetName(box,"Speaker "+name); form.Children.Add(box);return box; }
        var width=Input("Width",current.Width.ToString()); var height=Input("Height",current.Height.ToString());
        var size=Input("Font size",current.FontSize.ToString()); var foreground=Input("Text color",current.Foreground); var background=Input("Background color",current.Background);
        var transparent=new CheckBox { Content="Transparent speaker background", IsChecked=current.Transparent }; form.Children.Add(EventsDesign.Gap(transparent,10));
        var direction=new ComboBox { ItemsSource=new[]{"auto","rtl","ltr"}, SelectedItem=current.Direction }; EventsDesign.StyleCombo(direction); Label("Direction"); form.Children.Add(direction);
        var language=new ComboBox { ItemsSource=new[]{"en","ar"}, SelectedItem=current.Language }; EventsDesign.StyleCombo(language); Label("Language (no automatic translation)"); form.Children.Add(language);
        var fields=new WrapPanel(); form.Children.Add(fields);
        CheckBox Field(string name,bool value){var c=new CheckBox { Content=name,IsChecked=value, Margin=new(0,10,14,0) };fields.Children.Add(c);return c;}
        var nameField=Field("Name",current.Name);var title=Field("Title",current.Title);var affiliation=Field("Affiliation",current.Affiliation);var specialty=Field("Specialty",current.Specialty);var lecture=Field("Lecture",current.Lecture);var session=Field("Session",current.Session);
        form.Children.Add(EventsDesign.Gap(EventsDesign.Button("Apply speaker appearance",()=>
        {
            try {
                if(!int.TryParse(width.Text,out var w)||!int.TryParse(height.Text,out var h)||!int.TryParse(size.Text,out var f))throw new ArgumentException("Use whole-number dimensions and font size.");
                content.Configure(new(w,h,f,foreground.Text,background.Text,transparent.IsChecked==true,(string)direction.SelectedItem,(string)language.SelectedItem,nameField.IsChecked==true,title.IsChecked==true,affiliation.IsChecked==true,specialty.IsChecked==true,lecture.IsChecked==true,session.IsChecked==true));feedback.Text="Appearance applied. Publication selection unchanged.";
            }catch(ArgumentException e){feedback.Text=e.Message;}
            return Task.CompletedTask;
        }),12));
        Label("Live published preview — scaled to fit; browser uses applied pixel dimensions");
        var previewRows=new StackPanel(); var preview=new Border { Child=previewRows, Padding=new(24),BorderThickness=new(6,0,0,0) };
        form.Children.Add(new System.Windows.Controls.Viewbox { Child=preview, Stretch=Stretch.Uniform, MaxHeight=220,HorizontalAlignment=HorizontalAlignment.Left });
        var dimensions=EventsDesign.Text("",11); form.Children.Add(dimensions);
        var guideText=EventsDesign.Text("1. Start the shared loopback service using Start timer sources above.\n2. Select an event and lecture; inspect Selected, then Publish speaker. Static test events are fictional.\n3. Copy speaker URL. In OBS manually add a Browser Source and paste it.\n4. Set OBS width/height to the applied dimensions shown above. Position and scale manually.\n5. Choose transparency, fields and Arabic/English direction here, then Apply. Missing metadata is omitted; no translation is invented.\n6. Clear speaker hides the entire source including its background. Stopping AV or stale service also hides it. Restart starts cleared; republish explicitly.\nTroubleshooting: Start the service, confirm matching port/dimensions, refresh the OBS source cache, and republish if cleared. Keep all source URLs private. No internet, OBS scene changes, timer commands or browser audio are used.",11);
        guideText.TextWrapping=TextWrapping.Wrap;
        var guide=new Expander { Header="How to Add Speaker Information to OBS", Content=guideText, IsExpanded=controller.SpeakerGuideExpanded,Margin=new(0,12,0,0) };
        guide.Expanded+=(_,_)=>controller.SpeakerGuideExpanded=true; guide.Collapsed+=(_,_)=>controller.SpeakerGuideExpanded=false; form.Children.Add(guide);form.Children.Add(EventsDesign.Gap(feedback,10));
        var refresh=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(250) };
        SpeakerSample? shown=null;
        void Update()
        {
            url.Text=controller.SpeakerUrl;publish.IsEnabled=controller.Running&&content.Selected!=null;
            published.Text="Published: "+(content.Published is {} p?p.Name+" — "+p.Lecture:"none");
            var sample=content.Read();if(sample==shown)return;shown=sample;
            var a=sample.Appearance; dimensions.Text=$"Applied source dimensions: {a.Width} × {a.Height}; preview shows published content only.";
            preview.Width=a.Width;preview.Height=a.Height;preview.Background=a.Transparent?Brushes.Transparent:(Brush)new BrushConverter().ConvertFromString(a.Background)!;
            preview.BorderBrush=(Brush)new BrushConverter().ConvertFromString(a.Foreground)!;
            preview.FlowDirection=a.Direction=="rtl"?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
            preview.Visibility=sample.Speaker is null?Visibility.Hidden:Visibility.Visible;previewRows.Children.Clear();
            if(sample.Speaker is {} s)foreach(var text in new[]{s.Name,s.Title,s.Affiliation,s.Specialty,s.Lecture,s.Session})if(!string.IsNullOrWhiteSpace(text)){
                var row=new TextBlock { Text=text,FontSize=a.FontSize,Foreground=preview.BorderBrush,TextWrapping=TextWrapping.Wrap };
                if(a.Direction=="auto"&&text.Any(c=>c>='\u0600'&&c<='\u06ff'))row.FlowDirection=FlowDirection.RightToLeft;
                previewRows.Children.Add(row);
            }
        }
        refresh.Tick+=(_,_)=>Update(); Loaded+=(_,_)=>{Update();refresh.Start();}; Unloaded+=(_,_)=>refresh.Stop();
    }
}
