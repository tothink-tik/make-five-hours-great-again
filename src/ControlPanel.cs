using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AutoPilot {
    internal sealed partial class Dashboard {
        sealed class PickRow {
            internal string Key,Search;
            internal Border Outline;
            internal long Added;
            internal CheckBox Selected;
            internal ComboBox Priority;
        }
        readonly List<PickRow> items=new List<PickRow>();
        string sheetOwner="",pair="",speedOwner="";
        int sheetEpoch,weekBack;
        bool startingTest,workingPhone,loadingQueue,queueReady,queueLocked,expanded;
        internal TextBox Custom {get{return El<TextBox>("ResumePrompt");}}
        internal string Account {get{return Active.Latest==null?"":Active.Latest.User;}}
        bool VisibleBox(string name){return SheetVisible()&&El<StackPanel>(name).Visibility==Visibility.Visible;}
        void BindExtras(){
            Btn("EditQueue").Click+=async delegate{await OpenQueue();};
            Btn("PickTasks").Click+=async delegate{CloseSheet();await OpenQueue();};
            Btn("SaveQueue").Click+=delegate{SaveQueue();};
            Btn("ReloadPicks").Click+=async delegate{await LoadQueue(expanded);};
            Btn("MorePicks").Click+=async delegate{await LoadQueue(true);};
            El<TextBox>("PickFilter").TextChanged+=delegate{FilterChoices();};
            Btn("ClearPicks").Click+=delegate{foreach(var item in items)item.Selected.IsChecked=false;RefreshPickCount();};
            Btn("UseTemplate").Click+=delegate{Custom.Text=L.T("examplePrompt");};
            Btn("UseDefault").Click+=delegate{Custom.Text=L.T("continuePrompt");};
            Custom.TextChanged+=delegate{if(VisibleBox("QueueBox"))RefreshPickCount();};
            Btn("Stats").Click+=delegate{OpenStats();};
            Btn("StatsEarlier").Click+=delegate{weekBack=Math.Min(4,weekBack+1);PaintStats();};
            Btn("StatsLater").Click+=delegate{weekBack=Math.Max(0,weekBack-1);PaintStats();};
            System.ComponentModel.DependencyPropertyDescriptor.FromProperty(ComboBox.TextProperty,typeof(ComboBox)).AddValueChanged(ModelPicker,delegate{ModelEdited();});
            EffortPicker.SelectionChanged+=delegate{
                if(settingEffort||!VisibleBox("StatsBox"))return;
                startingTest=false;pendingEffort="";modelHint="";PaintSpeed();
            };
            Btn("DefaultSpeedModel").Click+=delegate{
                ModelPicker.Text=SpeedModels.Default;ResetEffortOptions("");startingTest=false;
                modelHint=L.T("defaultFilled");PaintSpeed();
            };
            Btn("SaveSpeedModel").Click+=delegate{
                startingTest=false;
                if(StoreModel())modelHint=L.F("savedModel",Live.State.SpeedModel+" · "+SpeedModels.EffortName(Effort));
                PaintSpeed();
            };
            Btn("GetSpeedModels").Click+=async delegate{await GetModels();};
            Btn("RunSpeed").Click+=async delegate{await SpeedClick();};
            Btn("Phone").Click+=delegate{OpenPhone();};
            Btn("BotHelp").Click+=delegate{
                try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://t.me/BotFather"){UseShellExecute=true});}
                catch{PhoneStatus(L.T("botFather"),true);}
            };
            Btn("CopyCode").Click+=delegate{
                try{Clipboard.SetText(pair);PhoneStatus(L.T("codeCopied"),false);}
                catch{PhoneStatus(L.T("copyManually"),true);}
            };
            Btn("PairBot").Click+=async delegate{await UseBot(true);};
            Btn("TestPhone").Click+=async delegate{await UseBot(false);};
            Btn("SavePhone").Click+=delegate{SavePhone();};
            Btn("ForgetPhone").Click+=delegate{
                var s=Live.State;
                s.PhoneEnabled=false;s.PhoneSecret="";s.PhoneSince=0;s.PhoneOwner="";
                s.Log(L.T("forgot"));Live.Persist();CloseSheet();
            };
        }
        void ResetExtras(){
            sheetEpoch++;startingTest=false;sheetOwner="";workingPhone=false;loadingModels=false;
            ModelPicker.IsDropDownOpen=false;EffortPicker.IsDropDownOpen=false;
            El<PasswordBox>("BotKey").Clear();El<TextBox>("ChatId").Clear();
            if(VisibleBox("QueueBox")){
                items.Clear();El<StackPanel>("ChoiceRows").Children.Clear();
                Custom.Clear();loadingQueue=false;queueReady=false;El<TextBox>("PickFilter").Clear();
            }
        }
        void RenderExtras(){
            var c=Active;
            var state=c.State;
            var who=Account;
            bool chosen=state.HasPicks(who);
            string preview=chosen?state.ResumePrompt.Replace('\n',' ').Replace('\r',' ').Replace('\t',' ').Trim():"";
            var line=Txt("QueuePreview");
            line.Text=chosen?L.F("selectedCount",state.Picks.Count)+"　·　"+preview:L.T("chosenOnly");
            line.ToolTip=chosen?state.ResumePrompt:L.T("queueTip");
            Btn("EditQueue").Content=state.Recover?L.T("viewQueue"):L.T("selectQueue");
            Btn("EditQueue").IsEnabled=!c.Busy&&!c.Faulted;
            Btn("PickTasks").IsEnabled=!c.Busy&&!c.Faulted;
            Btn("Phone").IsEnabled=!Demonstrating&&!c.Testing&&!c.Faulted;
            Btn("Phone").Foreground=Paint(state.PhoneEnabled?"#00846D":"#435E63");
            if(resumeTab&&!Demonstrating&&!state.Running&&!chosen&&c.Latest!=null&&Engine.Unsupported(c.Latest)==""){
                Btn("Toggle").Content=L.T("selectChats");
                Btn("Toggle").IsEnabled=!c.Busy&&!c.Faulted;
            }
            var day=state.Day(who,Daily.Stamp(c.Now()));
            var sample=state.LastSample(who);
            Txt("TodayCycles").Text=day==null||!day.HasWindow?"—":L.F("windowsCount",day.Ends.Count);
            Txt("TodayResumes").Text=day==null?"—":L.F("resumedCount",day.Resumes);
            Txt("RecentSpeed").Text=sample==null?"—":sample.Speed;
            Txt("RecentSpeed").ToolTip=sample==null?L.T("testInStats"):L.Kind(sample.LastKind)+(sample.LastModel==""?"":" · "+sample.LastModelLabel)+" · "+Clock.Local(sample.LastAt,"MM-dd HH:mm");
            if(startingTest&&speedOwner!=who)startingTest=false;
            if(VisibleBox("StatsBox"))PaintStats();
            if(VisibleBox("QueueBox"))RefreshPickCount();
            if(VisibleBox("PhoneBox"))PhoneControls();
        }
        internal Task OpenQueue(){return LoadQueue(false);}
        internal async Task LoadQueue(bool expand){
            if(Active.Busy||Active.Faulted||loadingQueue)return;
            var c=Active;
            bool reload=VisibleBox("QueueBox")&&queueReady;
            string before=sheetOwner;
            var draft=reload?items.Where(i=>i.Selected.IsChecked==true)
                .Select(i=>new Pick{Key=i.Key,Rank=3-i.Priority.SelectedIndex,Added=i.Added}).ToList():null;
            var text=reload?Custom.Text:"";
            int epoch=++sheetEpoch;
            loadingQueue=true;queueLocked=c.State.Recover||Demonstrating;
            if(!reload){
                queueReady=false;expanded=false;
                items.Clear();El<StackPanel>("ChoiceRows").Children.Clear();
                OpenSheet("QueueBox",L.T("priorities"));
                El<TextBox>("PickFilter").Clear();
                Custom.Text=L.T("continuePrompt");
            }
            Txt("QueueNote").Text=expand?L.T("loadingMore"):L.T("loadingChats");
            RefreshPickCount();
            try{
                var report=Demonstrating?Review.Sample(c.Now()):await c.Choices(expand);
                if(epoch!=sheetEpoch||c!=Active)return;
                sheetOwner=Account;
                if(sheetOwner.Length==0)throw new Notice(L.T("signInRefresh"));
                bool keep=reload&&before==sheetOwner;
                if(!keep)El<TextBox>("PickFilter").Clear();
                var prior=keep?draft:c.State.PickOwner==sheetOwner?c.State.Picks:new List<Pick>();
                Custom.Text=keep?text:c.State.PickOwner==sheetOwner?c.State.ResumePrompt:L.T("continuePrompt");
                items.Clear();El<StackPanel>("ChoiceRows").Children.Clear();
                var chosen=prior.ToDictionary(p=>p.Key);
                Func<Candidate,Pick> lookup=t=>{
                    Pick p;chosen.TryGetValue(Pick.KeyFor(sheetOwner,t.Id),out p);return p;
                };
                var ranked=report.Dialogs.OrderByDescending(t=>{
                    var choice=lookup(t);
                    return choice==null?0:choice.Rank;
                }).ThenByDescending(t=>t.Updated);
                foreach(var t in ranked){
                    string label=t.Title;
                    string folder="";
                    try{folder=Path.GetFileName((t.Folder??"").TrimEnd('\\','/'));}catch{}
                    string suffix=t.Id.Substring(Math.Max(0,t.Id.Length-8));
                    if(label=="")label=(folder!=""?folder:L.T("untitled"))+"   ·   …"+suffix;
                    var old=lookup(t);
                    var detail=t.Description+"   ·   "+Clock.Local(t.Updated,"MM-dd HH:mm")+"   ·   "+t.Ref;
                    if(folder!=""&&t.Title!=""&&folder!=label)detail+="   ·   "+folder;
                    string hint=label+"\n"+t.Id+(string.IsNullOrEmpty(t.Folder)?"":"\n"+t.Folder);
                    AddChoice(Pick.KeyFor(sheetOwner,t.Id),old,label,detail,t.QuotaStop,hint);
                }
                foreach(var missing in prior.Where(p=>!items.Any(row=>row.Key==p.Key)))
                    AddChoice(missing.Key,missing,L.T("missingChat"),missing.Key.Substring(0,8)+"   ·   "+L.T("skipMissing"),false,"");
                queueReady=true;expanded=expand;
                Txt("QueueNote").Text=queueLocked?L.T("locked"):
                    items.Count==0?L.T("noChats"):
                    expand?L.T("twoHundred"):
                    L.T("latestList");
            }catch(Exception e){
                if(epoch==sheetEpoch)Txt("QueueNote").Text=e is Notice?e.Message:L.T("loadError");
            } finally{
                if(epoch==sheetEpoch){loadingQueue=false;FilterChoices();RefreshPickCount();}
            }
        }
        void FilterChoices(){
            var filter=El<TextBox>("PickFilter").Text.Trim();
            Txt("FilterHint").Visibility=filter.Length==0?Visibility.Visible:Visibility.Collapsed;
            int visible=0;
            foreach(var row in items){
                bool show=filter==""||row.Search.IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0;
                row.Outline.Visibility=show?Visibility.Visible:Visibility.Collapsed;
                if(show)visible++;
            }
            Txt("NoPicksFound").Visibility=filter!=""&&visible==0&&queueReady?Visibility.Visible:Visibility.Collapsed;
            El<ScrollViewer>("ChoiceScroll").ScrollToTop();
        }
        void AddChoice(string key,Pick old,string label,string detail,bool failed,string hint){
            var row=new Grid{Margin=new Thickness(1,1,1,3)};
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(L.IsChinese?81:112)});
            var box=new CheckBox{Content=null,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(8,3,0,3),
                Margin=new Thickness(9,3,1,3),IsChecked=old!=null,IsEnabled=!queueLocked};
            var text=new StackPanel{Width=L.IsChinese?337:303};
            text.Children.Add(new TextBlock{Text=label,FontSize=13.5,FontWeight=FontWeights.SemiBold,Foreground=Paint("#173639"),
                TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=hint==""?label:hint});
            text.Children.Add(new TextBlock{Text=detail,Margin=new Thickness(0,4,0,0),FontSize=12,Foreground=Paint(failed?"#96500B":"#566F73"),
                TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=hint==""?detail:detail+"\n"+hint});
            box.Content=text;
            var rank=new ComboBox{ItemsSource=new[]{L.T("high"),L.T("medium"),L.T("low")},Height=30,FontSize=13,VerticalAlignment=VerticalAlignment.Center,
                Margin=new Thickness(3,0,8,0),SelectedIndex=old==null?1:3-old.Rank,IsEnabled=!queueLocked&&old!=null,
                ToolTip=L.T("selectPriority")};
            System.Windows.Automation.AutomationProperties.SetName(rank,L.T("priority")+" · "+label);
            var view=new PickRow{Key=key,Added=old==null?0:old.Added,Selected=box,Priority=rank};
            items.Add(view);
            var border=new Border{CornerRadius=new CornerRadius(8),Child=row,Margin=new Thickness(0,1,0,1)};
            view.Search=label+"\n"+detail+"\n"+hint;view.Outline=border;
            Action color=()=>{
                border.Background=Paint(box.IsChecked==true?"#E9F6F2":"#FAFCFB");
                rank.IsEnabled=!queueLocked&&box.IsChecked==true;
            };
            box.Checked+=delegate{color();RefreshPickCount();};box.Unchecked+=delegate{color();RefreshPickCount();};
            // A priority change must never opt an unselected conversation into a future turn.
            Grid.SetColumn(rank,1);row.Children.Add(box);row.Children.Add(rank);
            color();El<StackPanel>("ChoiceRows").Children.Add(border);
        }
        void RefreshPickCount(){
            bool writable=!loadingQueue&&queueReady&&!queueLocked&&Account==sheetOwner&&sheetOwner!=""&&!Active.Busy&&!Active.Faulted;
            El<StackPanel>("ChoiceRows").IsEnabled=!loadingQueue;
            Btn("MorePicks").IsEnabled=!loadingQueue&&!Active.Busy&&!Demonstrating&&!expanded;
            Btn("MorePicks").Content=expanded?L.T("expanded"):L.T("more");
            int n=items.Count(r=>r.Selected.IsChecked==true);
            Txt("PickTotal").Text=n>20?L.T("maxChats"):L.F("selected",n);
            Txt("PromptCounter").Text=Custom.Text.Length+" / 1500　"+L.T("promptHint");
            Custom.IsReadOnly=!writable;
            Btn("ClearPicks").IsEnabled=Btn("UseTemplate").IsEnabled=Btn("UseDefault").IsEnabled=writable;
            Btn("ReloadPicks").IsEnabled=!loadingQueue&&!Active.Busy;
            Btn("SaveQueue").Content=queueLocked?L.T("back"):n==0?L.T("saveEmpty"):L.F("saveCount",n);
            Btn("SaveQueue").IsEnabled=queueLocked||(writable&&n<=20&&Options.ValidPrompt(Custom.Text));
        }
        void SaveQueue(){
            if(queueLocked){CloseSheet();return;}
            if(!queueReady||sheetOwner!=Account||Active.Busy||Active.State.Recover||Demonstrating)return;
            var picks=items.Where(p=>p.Selected.IsChecked==true).Select(p=>new Pick{
                Key=p.Key,Rank=3-p.Priority.SelectedIndex,Added=p.Added>0?p.Added:Live.Now()}).ToList();
            try{
                Live.State.Select(sheetOwner,picks,Custom.Text);
                Live.State.Log(L.F("savedChats",picks.Count));
                if(Live.Persist())CloseSheet();
            }catch(Notice ex){Txt("QueueNote").Text=ex.Message;}
        }

        ComboBox ModelPicker {get{return El<ComboBox>("SpeedModelBox");}}
        ComboBox EffortPicker {get{return El<ComboBox>("SpeedEffortBox");}}
        string Effort {get{return EffortPicker.SelectedValue as string??"";}}
        string pendingModel="",pendingEffort="",modelHint="",catalogOwner="",catalogPath="";
        bool loadingModels,settingPicker,settingEffort;
        List<SpeedModelInfo> catalog=new List<SpeedModelInfo>();
        void ResetModelOptions(IEnumerable<string> models,string text){
            settingPicker=true;
            try{
                ModelPicker.ItemsSource=models.Distinct(StringComparer.Ordinal).ToArray();
                ModelPicker.Text=text;
            } finally {settingPicker=false;}
        }
        void ResetEffortOptions(string selected){
            string model=SpeedModels.Normalize(ModelPicker.Text);
            var match=catalog.FirstOrDefault(m=>m.Id==model);
            var available=match==null?null:match.Efforts;
            var values=new List<string>{""};
            values.AddRange(available??SpeedModels.CommonEfforts);
            if(!values.Contains(selected)){
                if(available==null&&SpeedModels.ValidEffort(selected))values.Add(selected);
                else {
                    selected="";
                    modelHint=L.T("resetEffort");
                }
            }
            settingEffort=true;
            try{
                EffortPicker.ItemsSource=values.Select(e=>new KeyValuePair<string,string>(e,SpeedModels.EffortName(e))).ToArray();
                EffortPicker.SelectedValue=selected;
            }finally{settingEffort=false;}
        }
        void ResetSavedModel(){
            var options=Active.State;
            if(catalogOwner!=Account||catalogPath!=options.Cli){catalog.Clear();catalogOwner=Account;catalogPath=options.Cli;}
            ResetModelOptions(catalog.Count==0?new[]{options.SpeedModel,SpeedModels.Default}:catalog.Select(m=>m.Id),options.SpeedModel);
            ResetEffortOptions(options.SpeedEffort);
        }
        void ModelEdited(){
            if(settingPicker||!VisibleBox("StatsBox"))return;
            startingTest=false;pendingModel="";modelHint="";
            ResetEffortOptions(Effort);
            PaintSpeed();
        }
        bool StoreModel(){
            if(Demonstrating||Live.Busy||Live.Faulted||loadingModels)return false;
            string model=SpeedModels.Normalize(ModelPicker.Text),effort=Effort;
            if(model==""||EffortPicker.SelectedIndex<0)return false;
            if(Live.State.SpeedModel!=model||Live.State.SpeedEffort!=effort){
                Live.State.SpeedModel=model;Live.State.SpeedEffort=effort;Live.SpeedNote="";
                if(!Live.Persist())return false;
            }
            settingPicker=true;
            try{ModelPicker.Text=model;}finally{settingPicker=false;}
            return true;
        }
        internal async Task GetModels(){
            if(Demonstrating||Live.Busy||Live.Faulted||Live.State.Running||loadingModels)return;
            int current=sheetEpoch;string account=Account;
            startingTest=false;loadingModels=true;modelHint=L.T("loadingModels");
            PaintSpeed();
            try{
                var rows=await Live.ReadSpeedModels();
                if(current!=sheetEpoch||account!=Account)return;
                var text=ModelPicker.Text;var strength=Effort;
                catalogOwner=account;catalogPath=Live.State.Cli;catalog=rows;
                var ids=rows.Select(m=>m.Id).ToList();
                ResetModelOptions(ids,text);
                modelHint=ids.Contains(SpeedModels.Normalize(text))?
                    L.F("modelCount",ids.Count):
                    L.F("unknownModel",ids.Count);
                ResetEffortOptions(strength);
                loadingModels=false;PaintSpeed();
                if(ModelPicker.IsLoaded&&ModelPicker.IsVisible)ModelPicker.IsDropDownOpen=true;
            }catch(Notice e){if(current==sheetEpoch)modelHint=e.Message;}
            finally{if(current==sheetEpoch){loadingModels=false;PaintSpeed();}}
        }
        internal void OpenStats(){
            startingTest=false;pendingModel="";pendingEffort="";loadingModels=false;modelHint="";weekBack=0;
            ResetSavedModel();
            OpenSheet("StatsBox",Demonstrating?L.T("demoStats"):L.T("usageStats"));
            PaintStats();
        }
        static TextBlock StatText(string value,double width,bool header,bool bold=false){
            return new TextBlock{Text=value,Width=width,FontSize=header?11.5:13,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                Foreground=Paint(header?"#667A7C":bold?"#006B5F":"#314D50"),VerticalAlignment=VerticalAlignment.Center,
                TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=value};
        }
        void DayRow(string date,Daily day,bool today,bool heading=false){
            var row=new StackPanel{Orientation=Orientation.Horizontal,Height=heading?26:30};
            row.Children.Add(StatText(date,62,heading,today));
            var bar=new Grid{Width=45,Height=6,VerticalAlignment=VerticalAlignment.Center};
            if(day!=null&&day.HasWindow){
                bar.Children.Add(new Border{Background=Paint("#DEEBE8"),CornerRadius=new CornerRadius(3)});
                bar.Children.Add(new Border{Background=Paint("#16A68F"),CornerRadius=new CornerRadius(3),
                    Width=45.0*Math.Min(5,day.Ends.Count)/5,HorizontalAlignment=HorizontalAlignment.Left});
                bar.ToolTip=L.F("windowsCount",day.Ends.Count);
            }
            row.Children.Add(bar);
            row.Children.Add(StatText(heading?L.T("windows"):day==null||!day.HasWindow?"—":day.Ends.Count.ToString(),65,heading,today));
            row.Children.Add(StatText(heading?L.T("resumes"):day==null?"—":day.Resumes.ToString(),72,heading));
            row.Children.Add(StatText(heading?L.T("ping"):day==null?"—":day.Checkins.ToString(),72,heading));
            row.Children.Add(StatText(heading?L.T("tests"):day==null?"—":day.Tests.ToString(),65,heading));
            row.Children.Add(StatText(heading?L.T("average"):day==null||day.Samples==0?"—":day.Rate.ToString("0.0",CultureInfo.InvariantCulture),107,heading));
            El<StackPanel>("DayRows").Children.Add(new Border{Background=Paint(today?"#EAF7F3":heading?"#F3F6F6":"#FFFFFF"),CornerRadius=new CornerRadius(7),Child=row});
        }
        void PaintStats(){
            var c=Active;
            long now=c.Now();
            var day0=DateTimeOffset.FromUnixTimeSeconds(now).LocalDateTime.Date;
            var day=day0.AddDays(-7*weekBack);
            int count=Math.Min(7,31-7*weekBack);
            var owner=Account;
            var recent=c.State.LastSample(owner);
            Txt("SpeedValue").Text=recent==null?"—":recent.Speed;
            Txt("SpeedDetail").Text=recent==null?L.T("noSample"):
                Clock.Local(recent.LastAt,"MM-dd HH:mm")+"　·　"+L.Kind(recent.LastKind)+(recent.LastModel==""?"":"  ·  "+recent.LastModelLabel)+"  ·  "+recent.LastOutput+" "+L.T("outputTokens")+" / "+(recent.LastMs/1000.0).ToString("0.000")+" "+L.T("durationSec");
            Txt("SpeedDetail").ToolTip=Txt("SpeedDetail").Text+(recent!=null&&recent.LastEffort=="ultra"?"\n"+L.T("ultraNote"):"");
            var container=El<StackPanel>("DayRows");
            container.Children.Clear();DayRow(L.T("date"),null,false,true);
            int windows=0;bool seen=false;
            for(int i=0;i<count;i++){
                var date=day.AddDays(-i);bool today=date==day0;
                var entry=c.State.Day(owner,date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
                if(entry!=null&&entry.HasWindow){windows+=entry.Ends.Count;seen=true;}
                DayRow(today?L.T("today"):date.ToString("MM-dd"),entry,today);
            }
            Txt("PeriodTitle").Text=(weekBack==0?L.T("sevenDays"):day.AddDays(1-count).ToString("MM-dd")+" – "+day.ToString("MM-dd"))+
                (seen?"　·　"+L.F("windowsCount",windows):"　·　"+L.T("noneObserved"));
            Btn("StatsEarlier").IsEnabled=weekBack<4;Btn("StatsLater").IsEnabled=weekBack>0;
            PaintSpeed();
        }
        void PaintSpeed(){
            var c=Active;
            if((catalogOwner!=Account||catalogPath!=c.State.Cli)&&!loadingModels){
                startingTest=false;modelHint="";ResetSavedModel();
            }
            string model=SpeedModels.Normalize(ModelPicker.Text),effort=Effort;
            if(startingTest&&(pendingModel!=model||pendingEffort!=effort||speedOwner!=Account))startingTest=false;
            bool editable=!Demonstrating&&!c.Faulted&&!c.Busy&&!loadingModels;
            bool allow=editable&&!c.State.Running&&model!=""&&EffortPicker.SelectedIndex>=0&&Controller.TestAllowed(c.Latest);
            ModelPicker.IsEnabled=Btn("DefaultSpeedModel").IsEnabled=editable;
            EffortPicker.IsEnabled=editable&&model!=""&&EffortPicker.Items.Count>1;
            Btn("GetSpeedModels").IsEnabled=editable&&!c.State.Running;
            Btn("SaveSpeedModel").IsEnabled=editable&&model!=""&&EffortPicker.SelectedIndex>=0;
            Btn("RunSpeed").Content=c.Testing?L.T("stopWaiting"):startingTest?L.T("sendTest"):L.T("runTest");
            Btn("RunSpeed").IsEnabled=allow||c.Testing;
            Txt("SpeedNote").Text=Demonstrating?L.T("mockSpeed"):
                c.Testing?c.SpeedNote:loadingModels?L.T("checkingModels"):
                startingTest?L.F("testConfirm",model+" · "+SpeedModels.EffortName(effort))+
                    (effort=="ultra"?"\n"+L.T("ultraNote"):""):
                model==""?L.T("enterModel"):
                modelHint!=""?modelHint:
                c.State.Running?L.T("disableFirst"):
                effort=="ultra"&&(model!=c.State.SpeedModel||effort!=c.State.SpeedEffort)?L.T("ultraNote"):
                (model!=c.State.SpeedModel||effort!=c.State.SpeedEffort)?L.T("unsaved"):
                c.SpeedNote!=""?c.SpeedNote:!allow?L.T("checkAccess"):
                L.T("speedHint");
            Txt("SpeedNote").ToolTip=Txt("SpeedNote").Text;
        }
        internal async Task SpeedClick(){
            if(Demonstrating)return;
            if(Live.Testing){Live.Cancel();return;}
            var model=SpeedModels.Normalize(ModelPicker.Text);
            if(model==""||EffortPicker.SelectedIndex<0||Live.Busy||loadingModels||Live.State.Running||Live.Faulted||!Controller.TestAllowed(Live.Latest))return;
            if(!startingTest||speedOwner!=Account||pendingModel!=model||pendingEffort!=Effort){
                speedOwner=Account;pendingModel=model;pendingEffort=Effort;startingTest=true;modelHint="";PaintSpeed();return;
            }
            startingTest=false;
            if(!StoreModel())return;
            modelHint="";
            await Live.Benchmark();
            if(VisibleBox("StatsBox"))PaintStats();
        }

        void PhoneStatus(string text,bool issue){
            Txt("PhoneNote").Text=text;Txt("PhoneNote").Foreground=Paint(issue?"#994712":"#176257");
        }
        void PhoneControls(){
            var s=Live.State;
            bool idle=!workingPhone&&!Live.Busy&&!Live.Faulted;
            Btn("PairBot").IsEnabled=Btn("TestPhone").IsEnabled=idle;
            Btn("SavePhone").IsEnabled=idle;
            Btn("ForgetPhone").IsEnabled=idle&&s.PhoneSecret!="";
            El<PasswordBox>("BotKey").IsEnabled=El<TextBox>("ChatId").IsEnabled=!workingPhone;
            El<CheckBox>("PhoneOn").IsEnabled=!workingPhone;
        }
        internal void OpenPhone(){
            if(Demonstrating)return;
            var s=Live.State;
            sheetEpoch++;sheetOwner=Account;workingPhone=false;
            OpenSheet("PhoneBox",L.T("phoneTitle"));
            El<CheckBox>("PhoneOn").IsChecked=s.PhoneEnabled&&s.PhoneOwner==sheetOwner;
            El<PasswordBox>("BotKey").Clear();
            El<TextBox>("ChatId").Clear();
            pair="FIVE-"+Guid.NewGuid().ToString("N").Substring(0,10);
            Txt("PairCode").Text=pair;
            bool saved=sheetOwner!=""&&s.PhoneOwner==sheetOwner&&s.PhoneSecret!="";
            Txt("BotHint").Text=saved?L.T("keepBot"):L.T("encrypted");
            PhoneStatus(!s.HasPicks(Account)?L.T("pickForPhone"):
                L.T("testFirst"),false);
            PhoneControls();
        }
        TelegramBot ReadBot(bool pairOnly){
            var s=Live.State;
            var token=El<PasswordBox>("BotKey").Password.Trim();
            var chat=El<TextBox>("ChatId").Text.Trim();
            if(token==""&&sheetOwner!=""&&sheetOwner==Account&&s.PhoneOwner==sheetOwner&&s.PhoneSecret!=""){
                var prior=TelegramBot.Open(s.PhoneSecret);
                token=prior.Token;
                if(chat=="")chat=prior.Chat;
            }
            return new TelegramBot(token,pairOnly?"1":chat);
        }
        async Task UseBot(bool matching){
            if(Demonstrating||workingPhone||Live.Busy)return;
            int epoch=sheetEpoch;
            try{
                if(Account==""||Account!=sheetOwner)throw new Notice(L.T("reopenSettings"));
                var bot=ReadBot(matching);
                workingPhone=true;PhoneControls();
                var code=pair;
                PhoneStatus(matching?L.T("pairing"):L.T("sendingAlert"),false);
                if(matching){
                    string chat=await Task.Run(()=>TelegramBot.Pair(bot.Token,code,Live.PhoneTransport));
                    if(epoch!=sheetEpoch)return;
                    El<TextBox>("ChatId").Text=chat;
                    PhoneStatus(L.T("foundId"),false);
                }else{
                    await Task.Run(()=>bot.Send(L.Name+"\n"+L.T("sampleAlert"),Live.PhoneTransport));
                    if(epoch==sheetEpoch)PhoneStatus(L.T("sentAlert"),false);
                }
            }catch(Exception ex){if(epoch==sheetEpoch)PhoneStatus(ex is Notice?ex.Message:L.T("noReceipt"),true);}
            finally{if(epoch==sheetEpoch){workingPhone=false;PhoneControls();}}
        }
        void SavePhone(){
            if(Demonstrating||workingPhone||Live.Busy)return;
            bool enabled=El<CheckBox>("PhoneOn").IsChecked==true;
            var s=Live.State;
            try{
                if(enabled){
                    if(Account==""||Account!=sheetOwner)throw new Notice(L.T("verifyUser"));
                    if(!s.HasPicks(Account))throw new Notice(L.T("selectForPhone"));
                    var bot=ReadBot(false);
                    s.PhoneSecret=bot.Protect();s.PhoneOwner=Account;s.PhoneSince=Live.Now();
                    Live.NextPhone=0;
                    Live.CheckAt=Live.Now()+1;
                }
                s.PhoneEnabled=enabled;
                s.Log(enabled?L.T("telegramOn"):L.T("telegramOff"));
                if(Live.Persist())CloseSheet();
            }catch(Notice ex){PhoneStatus(ex.Message,true);}
        }
    }
}
