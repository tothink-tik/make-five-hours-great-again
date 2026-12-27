using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace AutoPilot {
    internal sealed partial class Dashboard {
        internal ComboBox LanguagePicker {get{return El<ComboBox>("LanguagePicker");}}
        void BindLanguage(){
            UpdateResources();
            Btn("LanguageButton").Click+=delegate {
                OpenSheet("ConfigBox",Demonstrating?L.T("language"):L.T("settings"));
                // Wait for the settings pane to become visible before positioning the popup.
                Win.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(delegate {
                    if (!LanguagePicker.IsVisible||!VisibleBox("ConfigBox"))return;
                    LanguagePicker.Focus();
                    LanguagePicker.IsDropDownOpen=true;
                }));
            };
        }
        void ShowLanguages(){
            El<StackPanel>("LiveConfig").Visibility=Demonstrating?Visibility.Collapsed:Visibility.Visible;
            var options=new List<KeyValuePair<string,string>>();
            string currentSystem=L.Resolve("",System.Globalization.CultureInfo.CurrentUICulture.Name);
            var system=L.Languages.First(p=>p.Key==currentSystem);
            options.Add(new KeyValuePair<string,string>("",L.T("system")+" · "+system.Value));
            options.AddRange(L.Languages);
            LanguagePicker.ItemsSource=options;
            LanguagePicker.SelectedValue=L.Preference;
            Btn("SaveConfig").Content=Demonstrating?L.T("saveLanguage"):L.T("saveSettings");
        }
        void ApplyLanguage(){
            if(LanguagePicker.SelectedIndex<0)return;
            string pref=L.Normalize(LanguagePicker.SelectedValue as string);
            Active.State.Language=pref;
            SwitchLanguage(pref);
        }
        internal void SwitchLanguage(string pref){
            if(pref==L.Preference&&L.Code==L.Resolve(pref,System.Globalization.CultureInfo.CurrentUICulture.Name))return;
            // Existing activity records and user text must never be translated or re-sent.
            var view=Active.View;
            string titleKey=view==null?null:L.Keys.FirstOrDefault(k=>L.T(k)==view.Title);
            string detailKey=view==null?null:L.Keys.FirstOrDefault(k=>L.T(k)==view.Detail);
            L.Use(pref);
            if(titleKey!=null)view.Title=L.T(titleKey);
            if(detailKey!=null)view.Detail=L.T(detailKey);
            UpdateResources();
            if(tray!=null) {
                var list=tray.ContextMenuStrip.Items;
                list[0].Text=L.T("showWindow");
                list[1].Text=L.T("refreshQuota");
                stopItem.Text=L.T("stopAll");
                list[4].Text=L.T("quit");
            }
        }
        void UpdateResources(){
            foreach(var key in L.Keys)Win.Resources["loc."+key]=L.T(key);
            Win.Title=L.Name;
            Txt("ProductName").Text=L.ShortName;
            Win.Language=XmlLanguage.GetLanguage(L.Code);
            Win.FontFamily=new System.Windows.Media.FontFamily(L.Code=="ja"?"Yu Gothic UI, Meiryo, Segoe UI":
                L.Code=="ko"?"Malgun Gothic, Segoe UI":L.Code=="zh-TW"?"Microsoft JhengHei UI, Segoe UI":
                L.Code=="th"?"Leelawadee UI, Segoe UI":L.Code=="bn"||L.Code=="hi"||L.Code=="si"?"Nirmala UI, Segoe UI":
                "Segoe UI, Microsoft YaHei UI, Microsoft JhengHei UI");
            Txt("ProductName").ToolTip=L.Name;
            Txt("LanguageHint").Visibility=L.Code=="en"?Visibility.Collapsed:Visibility.Visible;
            Btn("LanguageButton").ToolTip=L.T("language")+(L.Code=="en"?"":" · Language");
        }
    }
}
