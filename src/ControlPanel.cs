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
            Btn("UseTemplate").Click+=delegate{Custom.Text="继续完成剩余任务，完成后运行全部测试";};
            Btn("UseDefault").Click+=delegate{Custom.Text="继续";};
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
                modelHint="已填入 gpt-6.2-sol · 跟随 Codex。点「保存」即可记住。";PaintSpeed();
            };
            Btn("SaveSpeedModel").Click+=delegate{
                startingTest=false;
                if(StoreModel())modelHint="已保存 "+Live.State.SpeedModel+" · "+SpeedModels.EffortName(Effort)+"。未发送请求。";
                PaintSpeed();
            };
            Btn("GetSpeedModels").Click+=async delegate{await GetModels();};
            Btn("RunSpeed").Click+=async delegate{await SpeedClick();};
            Btn("Phone").Click+=delegate{OpenPhone();};
            Btn("BotHelp").Click+=delegate{
                try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://t.me/BotFather"){UseShellExecute=true});}
                catch{PhoneStatus("请在 Telegram 搜索官方 @BotFather。",true);}
            };
            Btn("CopyCode").Click+=delegate{
                try{Clipboard.SetText(pair);PhoneStatus("已复制。私发给你的机器人后，点击「识别私聊 ID」。",false);}
                catch{PhoneStatus("请手动复制绑定码。",true);}
            };
            Btn("PairBot").Click+=async delegate{await UseBot(true);};
            Btn("TestPhone").Click+=async delegate{await UseBot(false);};
            Btn("SavePhone").Click+=delegate{SavePhone();};
            Btn("ForgetPhone").Click+=delegate{
                var s=Live.State;
                s.PhoneEnabled=false;s.PhoneSecret="";s.PhoneSince=0;s.PhoneOwner="";
                s.Log("已清除机器人配置。");Live.Persist();CloseSheet();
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
            line.Text=chosen?"已选 "+state.Picks.Count+" 个对话　·　"+preview:"仅续跑已勾选且因额度耗尽而失败的对话";
            line.ToolTip=chosen?state.ResumePrompt:"选择对话并设置优先级和续跑提示词";
            Btn("EditQueue").Content=state.Recover?"查看队列  ›":"选择与排序  ›";
            Btn("EditQueue").IsEnabled=!c.Busy&&!c.Faulted;
            Btn("PickTasks").IsEnabled=!c.Busy&&!c.Faulted;
            Btn("Phone").IsEnabled=!Demonstrating&&!c.Testing&&!c.Faulted;
            Btn("Phone").Foreground=Paint(state.PhoneEnabled?"#00846D":"#435E63");
            if(resumeTab&&!Demonstrating&&!state.Running&&!chosen&&c.Latest!=null&&Engine.Unsupported(c.Latest)==""){
                Btn("Toggle").Content="选择续跑对话";
                Btn("Toggle").IsEnabled=!c.Busy&&!c.Faulted;
            }
            var day=state.Day(who,Daily.Stamp(c.Now()));
            var sample=state.LastSample(who);
            Txt("TodayCycles").Text=day==null||!day.HasWindow?"—":day.Ends.Count+" 轮";
            Txt("TodayResumes").Text=day==null?"—":day.Resumes+" 次";
            Txt("RecentSpeed").Text=sample==null?"—":sample.Speed;
            Txt("RecentSpeed").ToolTip=sample==null?"在统计页可手动测速":sample.LastKind+(sample.LastModel==""?"":" · "+sample.LastModelLabel)+" · "+Clock.Local(sample.LastAt,"MM-dd HH:mm");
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
                OpenSheet("QueueBox","对话与优先级");
                El<TextBox>("PickFilter").Clear();
                Custom.Text="继续";
            }
            Txt("QueueNote").Text=expand?"正在加载更多本地对话…":"正在读取近期对话和最近一轮状态…";
            RefreshPickCount();
            try{
                var report=Demonstrating?Review.Sample(c.Now()):await c.Choices(expand);
                if(epoch!=sheetEpoch||c!=Active)return;
                sheetOwner=Account;
                if(sheetOwner.Length==0)throw new Notice("请先刷新额度并确认登录。");
                bool keep=reload&&before==sheetOwner;
                if(!keep)El<TextBox>("PickFilter").Clear();
                var prior=keep?draft:c.State.PickOwner==sheetOwner?c.State.Picks:new List<Pick>();
                Custom.Text=keep?text:c.State.PickOwner==sheetOwner?c.State.ResumePrompt:"继续";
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
                    if(label=="")label=(folder!=""?folder:"未命名对话")+"   ·   …"+suffix;
                    var old=lookup(t);
                    var detail=t.Description+"   ·   "+Clock.Local(t.Updated,"MM-dd HH:mm")+"   ·   "+t.Ref;
                    if(folder!=""&&t.Title!=""&&folder!=label)detail+="   ·   "+folder;
                    string hint=label+"\n"+t.Id+(string.IsNullOrEmpty(t.Folder)?"":"\n"+t.Folder);
                    AddChoice(Pick.KeyFor(sheetOwner,t.Id),old,label,detail,t.QuotaStop,hint);
                }
                foreach(var missing in prior.Where(p=>!items.Any(row=>row.Key==p.Key)))
                    AddChoice(missing.Key,missing,"暂时找不到的已选对话","编号 "+missing.Key.Substring(0,8)+"   ·   找不到时不会发送，可取消勾选",false,"");
                queueReady=true;expanded=expand;
                Txt("QueueNote").Text=queueLocked?"当前只读。退出演示或关闭自动续跑后，可以修改选择。":
                    items.Count==0?"未找到本地对话。请先用 Codex 开始一个任务，再刷新。":
                    expand?"最多列出近期 200 个对话。较早的对话会在续跑前核对状态。":
                    "列出最近 20 个对话和已有选择。悬停核对目录，勾选自己的任务。";
            }catch(Exception e){
                if(epoch==sheetEpoch)Txt("QueueNote").Text=e is Notice?e.Message:"对话加载失败，请刷新后再试。";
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
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(81)});
            var box=new CheckBox{Content=null,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(8,3,0,3),
                Margin=new Thickness(9,3,1,3),IsChecked=old!=null,IsEnabled=!queueLocked};
            var text=new StackPanel{Width=337};
            text.Children.Add(new TextBlock{Text=label,FontSize=13.5,FontWeight=FontWeights.SemiBold,Foreground=Paint("#173639"),
                TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=hint==""?label:hint});
            text.Children.Add(new TextBlock{Text=detail,Margin=new Thickness(0,4,0,0),FontSize=12,Foreground=Paint(failed?"#96500B":"#566F73"),
                TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=hint==""?detail:detail+"\n"+hint});
            box.Content=text;
            var rank=new ComboBox{ItemsSource=new[]{"高","中","低"},Height=30,FontSize=13,VerticalAlignment=VerticalAlignment.Center,
                Margin=new Thickness(3,0,8,0),SelectedIndex=old==null?1:3-old.Rank,IsEnabled=!queueLocked&&old!=null,
                ToolTip="先勾选此对话，再调整优先级。"};
            System.Windows.Automation.AutomationProperties.SetName(rank,"优先级 · "+label);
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
            Btn("MorePicks").Content=expanded?"已展开":"更多对话";
            int n=items.Count(r=>r.Selected.IsChecked==true);
            Txt("PickTotal").Text=n>20?"最多选择 20 个对话":"已选 "+n+" / 20";
            Txt("PromptCounter").Text=Custom.Text.Length+" / 1500　仅用于续跑，在本机保存。请不要填写密码或密钥。";
            Custom.IsReadOnly=!writable;
            Btn("ClearPicks").IsEnabled=Btn("UseTemplate").IsEnabled=Btn("UseDefault").IsEnabled=writable;
            Btn("ReloadPicks").IsEnabled=!loadingQueue&&!Active.Busy;
            Btn("SaveQueue").Content=queueLocked?"返回":n==0?"保存空列表 · 不自动续跑":"保存 "+n+" 个对话及提示词";
            Btn("SaveQueue").IsEnabled=queueLocked||(writable&&n<=20&&Options.ValidPrompt(Custom.Text));
        }
        void SaveQueue(){
            if(queueLocked){CloseSheet();return;}
            if(!queueReady||sheetOwner!=Account||Active.Busy||Active.State.Recover||Demonstrating)return;
            var picks=items.Where(p=>p.Selected.IsChecked==true).Select(p=>new Pick{
                Key=p.Key,Rank=3-p.Priority.SelectedIndex,Added=p.Added>0?p.Added:Live.Now()}).ToList();
            try{
                Live.State.Select(sheetOwner,picks,Custom.Text);
                Live.State.Log("已保存 "+picks.Count+" 个指定对话及优先级。");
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
                    modelHint="新模型不支持之前的强度，已改为「跟随 Codex」。请核对后保存。";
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
            startingTest=false;loadingModels=true;modelHint="正在读取本机 CLI 的模型列表…";
            PaintSpeed();
            try{
                var rows=await Live.ReadSpeedModels();
                if(current!=sheetEpoch||account!=Account)return;
                var text=ModelPicker.Text;var strength=Effort;
                catalogOwner=account;catalogPath=Live.State.Cli;catalog=rows;
                var ids=rows.Select(m=>m.Id).ToList();
                ResetModelOptions(ids,text);
                modelHint=ids.Contains(SpeedModels.Normalize(text))?
                    "已读取 "+ids.Count+" 个模型。强度选项会随所选模型更新。":
                    "当前 CLI 的 "+ids.Count+" 个可用模型中没有此 ID。可展开列表另选。";
                ResetEffortOptions(strength);
                loadingModels=false;PaintSpeed();
                if(ModelPicker.IsLoaded&&ModelPicker.IsVisible)ModelPicker.IsDropDownOpen=true;
            }catch(Notice e){if(current==sheetEpoch)modelHint=e.Message;}
            finally{if(current==sheetEpoch){loadingModels=false;PaintSpeed();}}
        }
        internal void OpenStats(){
            startingTest=false;pendingModel="";pendingEffort="";loadingModels=false;modelHint="";weekBack=0;
            ResetSavedModel();
            OpenSheet("StatsBox",Demonstrating?"使用统计 · 离线演示":"使用统计 · 本机观测");
            PaintStats();
        }
        static TextBlock StatText(string value,double width,bool header,bool bold=false){
            return new TextBlock{Text=value,Width=width,FontSize=header?12:13,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                Foreground=Paint(header?"#667A7C":bold?"#006B5F":"#314D50"),VerticalAlignment=VerticalAlignment.Center,
                TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=value};
        }
        void DayRow(string date,Daily day,bool today,bool heading=false){
            var row=new StackPanel{Orientation=Orientation.Horizontal,Height=heading?26:30};
            row.Children.Add(StatText(date,62,heading,today));
            var bar=new Grid{Width=77,Height=6,VerticalAlignment=VerticalAlignment.Center};
            if(day!=null&&day.HasWindow){
                bar.Children.Add(new Border{Background=Paint("#DEEBE8"),CornerRadius=new CornerRadius(3)});
                bar.Children.Add(new Border{Background=Paint("#16A68F"),CornerRadius=new CornerRadius(3),
                    Width=77.0*Math.Min(5,day.Ends.Count)/5,HorizontalAlignment=HorizontalAlignment.Left});
                bar.ToolTip="已观察到 "+day.Ends.Count+" 轮";
            }
            row.Children.Add(bar);
            row.Children.Add(StatText(heading?"轮数":day==null||!day.HasWindow?"—":day.Ends.Count.ToString(),51,heading,today));
            row.Children.Add(StatText(heading?"续跑":day==null?"—":day.Resumes.ToString(),58,heading));
            row.Children.Add(StatText(heading?"打卡":day==null?"—":day.Checkins.ToString(),58,heading));
            row.Children.Add(StatText(heading?"测速":day==null?"—":day.Tests.ToString(),54,heading));
            row.Children.Add(StatText(heading?"均速 (tok/s)":day==null||day.Samples==0?"—":day.Rate.ToString("0.0",CultureInfo.InvariantCulture),128,heading));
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
            Txt("SpeedDetail").Text=recent==null?"暂无速度样本。续跑、打卡和手动测速都可产生数据。":
                Clock.Local(recent.LastAt,"MM-dd HH:mm")+"　·　"+recent.LastKind+(recent.LastModel==""?"":"  ·  "+recent.LastModelLabel)+"  ·  "+recent.LastOutput+" 输出 tokens / "+(recent.LastMs/1000.0).ToString("0.000")+" 秒";
            Txt("SpeedDetail").ToolTip=Txt("SpeedDetail").Text+(recent!=null&&recent.LastEffort=="ultra"?"\nUltra 是 CLI 档位，单个请求可能使用 XHigh 强度。":"");
            var container=El<StackPanel>("DayRows");
            container.Children.Clear();DayRow("日期",null,false,true);
            int windows=0;bool seen=false;
            for(int i=0;i<count;i++){
                var date=day.AddDays(-i);bool today=date==day0;
                var entry=c.State.Day(owner,date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
                if(entry!=null&&entry.HasWindow){windows+=entry.Ends.Count;seen=true;}
                DayRow(today?"今天":date.ToString("MM-dd"),entry,today);
            }
            Txt("PeriodTitle").Text=(weekBack==0?"近 7 天":day.AddDays(1-count).ToString("MM-dd")+" – "+day.ToString("MM-dd"))+
                (seen?"　·　共 "+windows+" 轮":"　·　暂无窗口记录");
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
            Btn("RunSpeed").Content=c.Testing?"停止等待":startingTest?"确认发送 1 次测速请求":"测一次速度";
            Btn("RunSpeed").IsEnabled=allow||c.Testing;
            Txt("SpeedNote").Text=Demonstrating?"当前为模拟数据。离线演示不会发起真实测速。":
                c.Testing?c.SpeedNote:loadingModels?"正在读取可用模型，不消耗模型额度…":
                startingTest?"将使用并保存 "+model+" · "+SpeedModels.EffortName(effort)+"。确认后发送一次真实请求。"+
                    (effort=="ultra"?"\nUltra 是 CLI 档位，单个请求可能使用 XHigh 强度。":""):
                model==""?"请输入有效的模型 ID，例如 gpt-6.2-sol。不要填写链接、命令或密钥。":
                modelHint!=""?modelHint:
                c.State.Running?"自动任务会记录均速。手动测速前请先关闭当前模式。":
                effort=="ultra"&&(model!=c.State.SpeedModel||effort!=c.State.SpeedEffort)?"Ultra 是 CLI 档位，单个请求可能使用 XHigh 强度。":
                (model!=c.State.SpeedModel||effort!=c.State.SpeedEffort)?"已更改测速设置。可单独保存，确认测速时也会保存。":
                c.SpeedNote!=""?c.SpeedNote:!allow?"请确认已登录，且服务端允许普通用量。":
                "模型和推理强度只影响手动测速。点「可用模型」更新各型号的强度选项。";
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
            OpenSheet("PhoneBox","Telegram 完成通知");
            El<CheckBox>("PhoneOn").IsChecked=s.PhoneEnabled&&s.PhoneOwner==sheetOwner;
            El<PasswordBox>("BotKey").Clear();
            El<TextBox>("ChatId").Clear();
            pair="FIVE-"+Guid.NewGuid().ToString("N").Substring(0,10);
            Txt("PairCode").Text=pair;
            bool saved=sheetOwner!=""&&s.PhoneOwner==sheetOwner&&s.PhoneSecret!="";
            Txt("BotHint").Text=saved?"本账号已有加密配置。留空可沿用原 Token 和私聊 ID。":"Token 和私聊 ID 使用当前 Windows 用户加密保存在本机。";
            PhoneStatus(!s.HasPicks(Account)?"先在首页选择需要通知的对话。关闭自动续跑后仍可单独接收完成通知。":
                "启用前可发送测试通知。未收到确认时会记入本机记录，不自动重发。",false);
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
                if(Account==""||Account!=sheetOwner)throw new Notice("请先刷新 Codex 账号后重新打开设置。");
                var bot=ReadBot(matching);
                workingPhone=true;PhoneControls();
                var code=pair;
                PhoneStatus(matching?"正在匹配绑定码…":"正在发送测试通知…",false);
                if(matching){
                    string chat=await Task.Run(()=>TelegramBot.Pair(bot.Token,code,Live.PhoneTransport));
                    if(epoch!=sheetEpoch)return;
                    El<TextBox>("ChatId").Text=chat;
                    PhoneStatus("已找到匹配的私聊。请核对后保存，或先发送测试通知。",false);
                }else{
                    await Task.Run(()=>bot.Send(Brand.Name+"\n这是一条测试通知。",Live.PhoneTransport));
                    if(epoch==sheetEpoch)PhoneStatus("Telegram 已确认收到测试通知。请在手机上检查并保存设置。",false);
                }
            }catch(Exception ex){if(epoch==sheetEpoch)PhoneStatus(ex is Notice?ex.Message:"Telegram 未确认，请检查网络和配置。",true);}
            finally{if(epoch==sheetEpoch){workingPhone=false;PhoneControls();}}
        }
        void SavePhone(){
            if(Demonstrating||workingPhone||Live.Busy)return;
            bool enabled=El<CheckBox>("PhoneOn").IsChecked==true;
            var s=Live.State;
            try{
                if(enabled){
                    if(Account==""||Account!=sheetOwner)throw new Notice("请刷新后重新确认当前账号。");
                    if(!s.HasPicks(Account))throw new Notice("请先选择要通知的对话，再开启手机通知。");
                    var bot=ReadBot(false);
                    s.PhoneSecret=bot.Protect();s.PhoneOwner=Account;s.PhoneSince=Live.Now();
                    Live.NextPhone=0;
                    Live.CheckAt=Live.Now()+1;
                }
                s.PhoneEnabled=enabled;
                s.Log(enabled?"Telegram 完成通知已开启。":"Telegram 完成通知已关闭。");
                if(Live.Persist())CloseSheet();
            }catch(Notice ex){PhoneStatus(ex.Message,true);}
        }
    }
}
