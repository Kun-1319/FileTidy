// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Runtime.InteropServices;

namespace FileTidy {
    internal static partial class Tests {
        // Use sandbox moves to test the confirmation path without touching a real Recycle Bin.
        static void RecycleChecks() {
            var app=new Application();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            var temp=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@".artifacts\checks",Guid.NewGuid().ToString("N"));
            var root=Directory.CreateDirectory(Path.Combine(temp,"source")).FullName;
            var bin=Directory.CreateDirectory(Path.Combine(temp,"mockRecycle")).FullName;
            string[] names={"example.pdf","second.pdf","installer.exe","desktop.ini","svchost.exe","changed.txt","third.pdf"};
            foreach(var name in names)File.WriteAllText(Path.Combine(root,name),"fixture data");
            var data=Inventory.Read(new List<Source>{new Source("Source",root){Custom=true}});
            Assert(data.Rows.Count==5&&data.Sources[0].ProtectedCount==2,"protected files absent from the deletion UI");
            Func<int,Entry> file=i=>data.Rows.Single(x=>x.Name==names[i]);
            var ui=new Dashboard(new Journals(Path.Combine(temp,"history")),new Preferences{Language="zh",Theme="light"});
            var calls=new List<string>();
            bool sta=true;
            ui.SendToRecycle=e=>{
                sta&=Thread.CurrentThread.GetApartmentState()==ApartmentState.STA;
                if(e.Name==names[1])throw new IOException("simulated rejection");
                calls.Add(e.Name);File.Move(e.FullName,Path.Combine(bin,e.Name));
            };
            ui.Load(data);
            Action<string> click=name=>{
                var button=ui.El<Button>(name);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
            };
            Func<List<Entry>> pending=()=>ui.El<ItemsControl>("RecycleList").Items.Cast<Entry>().ToList();
            click("DeleteFiles");
            Assert(!pending().Any()&&ui.El<Button>("CancelDialog").Visibility==Visibility.Collapsed,"automatic first row is not consent");
            ui.CloseDialog(true);
            ui.ExplicitFocus=file(2);ui.Table.SelectedItem=file(2);click("DeleteFiles");
            Assert(pending().Single().FullName==file(2).FullName&&ui.El<TextBlock>("DialogText").Text.Contains("卸载"),"single installer click displays correct path and program warning");
            click("CancelDialog");
            Assert(calls.Count==0&&File.Exists(file(2).FullName)&&!pending().Any(),"Cancel preserves the file and clears confirmation state");
            file(0).Selected=true;file(1).Selected=true;
            click("DeleteFiles");
            Assert(pending().Count==2&&pending().All(x=>x.Name.EndsWith(".pdf")),"checked set wins over other focused installer");
            Assert(ui.El<Button>("ConfirmDialog").Content.ToString()=="移入回收站"&&!ui.El<Grid>("Screen").IsEnabled,"explicit recycling confirmation");
            ui.CloseDialog(false);
            ui.ConfirmRecycle(file(2));
            Assert(pending().Single().Name==names[2],"context menu targets only that row");
            ui.CloseDialog(false);
            file(5).Selected=true;click("DeleteFiles");
            var current=file(5);File.AppendAllText(current.FullName,"edited");
            click("ConfirmDialog");Wait(ui.RecycleWork);
            Assert(sta&&calls.SequenceEqual(new[]{names[0]})&&File.Exists(Path.Combine(bin,names[0])),"only validated files reach the STA adapter");
            Assert(File.Exists(current.FullName)&&File.Exists(file(1).FullName)&&File.Exists(file(2).FullName),"edited, rejected and unrelated files retained");
            Assert(ui.El<TextBlock>("DialogText").Text.Contains(names[5])&&ui.El<TextBlock>("DialogText").Text.Contains("simulated rejection"),"per-file failures reported");
            Assert(ui.Visible.Count==4&&ui.Visible.All(x=>!x.Selected)&&!ui.Shelf.Load().Any(),"list refreshed without polluting move history");
            ui.CloseDialog(true);
            int attempts=0;
            Action<Entry> log=x=>{attempts++;};
            var missing=Recycling.Run(new List<Entry>{file(2)},new List<Source>(),log).GetAwaiter().GetResult();
            Assert(missing.Failures.Count==1&&attempts==0,"disabled location rejected");
            var copy=Recycling.Snapshot(file(2));copy.FullName=file(6).FullName;
            var invalid=Recycling.Run(new List<Entry>{copy},data.Sources,log).GetAwaiter().GetResult();
            Assert(invalid.Failures.Count==1&&attempts==0,"mismatched path refused");
            var os=Recycling.Snapshot(file(6));os.FullName=Path.Combine(root,names[4]);os.Name=names[4];os.Identity=Native.Inspect(os.FullName);
            Assert(Recycling.Run(new List<Entry>{os},data.Sources,log).Result.Failures.Count==1&&attempts==0,"system-looking executable blocked on recheck");
            var same=Recycling.Run(new List<Entry>{file(6),file(6)},data.Sources,log).Result;
            Assert(same.Sent==1&&same.Failures.Count==1&&attempts==1,"same path submitted only once");
            GuardChecks(file(6));
            var en=new Dashboard(new Journals(Path.Combine(temp,"history")),new Preferences{Language="en",Theme="dark"});
            en.Load(ui.Scan);en.Select(true);
            Snapshot(en,"small-check",926,515);
            var left=en.El<StackPanel>("ItemTools");var right=en.El<StackPanel>("BatchTools");
            Assert(left.TranslatePoint(new Point(left.ActualWidth,0),right).X<=0,"small English toolbar separates delete and file commands");
            en.ConfirmRecycle();
            Assert(en.El<Button>("ConfirmDialog").Content.ToString()=="Move to Recycle Bin","English recycle confirmation");
            Snapshot(en,"small-delete",926,515);
            en.CloseDialog(false);
            en.GoTo(4).GetAwaiter().GetResult();
            Assert(!en.El<Grid>("FileCommands").IsVisible&&en.El<Grid>("FileCommands").Visibility==Visibility.Collapsed,"history has no deletion commands");
        }
        static void GuardChecks(Entry row) {
            var iid=typeof(IRecycleShellItem).GUID;
            int hr=RecycleBin.SHCreateItemFromParsingName(row.FullName,IntPtr.Zero,ref iid,out IRecycleShellItem item);
            if(hr!=0)Marshal.ThrowExceptionForHR(hr);
            try {
                using(var f=Native.CreateFile(row.FullName,0,7,IntPtr.Zero,3,0x00200000,IntPtr.Zero)) {
                    var denied=new RecycleGuard(row,f);
                    Assert(denied.PreDeleteItem(0,item)<0&&!denied.Confirmed,"shell request without recycle flag rejected");
                    var valid=new RecycleGuard(row,f);
                    Assert(valid.PreDeleteItem(0x80,item)==0,"real shell item validation without executing an operation");
                    Assert(valid.PostDeleteItem(0x80,item,0x00270008,new IntPtr(1))==0&&valid.Confirmed,"successful nonzero Windows recycle status recognized");
                    var rejected=new RecycleGuard(row,f);
                    Assert(rejected.PreDeleteItem(0x80,item)==0&&rejected.PostDeleteItem(0x80,item,0,IntPtr.Zero)<0&&!rejected.Confirmed,"no success without a Recycle Bin receipt");
                    var error=new RecycleGuard(row,f);
                    Assert(error.PreDeleteItem(0x80,item)==0&&error.PostDeleteItem(0x80,item,-1,new IntPtr(1))<0&&!error.Confirmed,"failed shell result stays failed");
                }
            } finally {if(item!=null)Marshal.ReleaseComObject(item);}
        }
    }
}
