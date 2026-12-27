using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Forms=System.Windows.Forms;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

class App {
    public class Swatch {
        public SolidColorBrush Sample {get;private set;}
        public string Hex {get;private set;}
        public string CssName {get;private set;}
        public bool ExactMatch {get;private set;}
        public string Label {get{return (ExactMatch?"":"≈ ")+CssName;}}
        static readonly SortedDictionary<string,Color> names=new SortedDictionary<string,Color>(StringComparer.Ordinal);
        static Swatch(){
            foreach(var prop in typeof(Colors).GetProperties(BindingFlags.Public|BindingFlags.Static)){
                var c=(Color)prop.GetValue(null,null);
                if(c.A==255)names[prop.Name]=c;
            }
            names["RebeccaPurple"]=Color.FromRgb(102,51,153);
        }
        public Swatch(int rgb){
            var color=Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
            Sample=new SolidColorBrush(color);
            Hex="#"+rgb.ToString("X6");
            int best=int.MaxValue;
            foreach(var pair in names){
                var c=pair.Value;
                int r=color.R-c.R,g=color.G-c.G,b=color.B-c.B;
                int distance=3*r*r+4*g*g+2*b*b;
                if(distance>=best)continue;
                best=distance;
                CssName=pair.Key;
                ExactMatch=distance==0;
            }
        }
    }
    List<int> usedColors=new List<int>();
    Action<string> copyText=Clipboard.SetText;
    int copyVersion;
    Filter.PaletteState paletteState;
    bool customColors;
    sealed class DialogOwner : Forms.IWin32Window {
        public IntPtr Handle {get;private set;}
        public DialogOwner(Window window){Handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;}
    }
    void EditColor(Swatch swatch){
        if(!save.IsEnabled || paletteState==null)return;
        var c=swatch.Sample.Color;
        using(var picker=new Forms.ColorDialog()){
            picker.FullOpen=true;
            picker.Color=System.Drawing.Color.FromArgb(c.R,c.G,c.B);
            int before=picker.Color.ToArgb()&0xffffff;
            if(picker.ShowDialog(new DialogOwner(win))!=Forms.DialogResult.OK)return;
            int after=picker.Color.ToArgb()&0xffffff;
            if(before==after)return;
            paletteState=paletteState.Replace(before,after);
            customColors=true;
            compare.IsChecked=false;
            Update();
        }
    }
    async void PaletteClick(object sender,RoutedEventArgs e){
        var button=e.OriginalSource as Button;
        var color=button==null?null:button.DataContext as Swatch;
        if(color==null)return;
        if((string)button.Tag=="Edit"){
            try{EditColor(color);}catch(Exception ex){Error("Kunne ikke ændre farven",ex);}
            return;
        }
        int version=++copyVersion;
        var feedback=Find<TextBlock>("CopyStatus");
        try{
            copyText(color.Hex);
            feedback.Text=color.Hex+" kopieret";
        }catch(Exception ex){
            Error("Kunne ikke kopiere til udklipsholderen",ex);
        }
        await Task.Delay(2000);
        if(version==copyVersion)feedback.Text="";
    }
    void SetColors(List<int> colors){
        Find<TextBlock>("CopyStatus").Text="";
        usedColors=colors;
        Find<ItemsControl>("Palette").ItemsSource=colors.ConvertAll(rgb=>new Swatch(rgb));
        Find<StackPanel>("PalettePanel").Visibility=colors.Count==0?Visibility.Collapsed:Visibility.Visible;
    }
    static string PaletteJson(List<int> colors){
        var serializer=new JavaScriptSerializer();
        var rows=colors.ConvertAll(value=>{
            var swatch=new Swatch(value);
            var c=swatch.Sample.Color;
            return serializer.Serialize(new {
                hex=swatch.Hex, rgb=new {r=c.R,g=c.G,b=c.B},
                cssName=swatch.CssName, exactMatch=swatch.ExactMatch
            });
        });
        return "[\n  "+string.Join(",\n  ",rows)+"\n]\n";
    }
    void ExportColors(){
        if(!save.IsEnabled || usedColors.Count==0)return;
        var dialog=new SaveFileDialog{
            Title="Eksportér farver som JSON",Filter="JSON-fil|*.json",DefaultExt=".json",
            FileName=Path.GetFileNameWithoutExtension(file)+"-farver.json"
        };
        if(dialog.ShowDialog(win)!=true)return;
        if(!string.Equals(Path.GetExtension(dialog.FileName),".json",StringComparison.OrdinalIgnoreCase)
           || string.Equals(Path.GetFullPath(file),dialog.FileName,StringComparison.OrdinalIgnoreCase)){
            Error("Kunne ikke gemme farverne",new InvalidOperationException("Vælg en ny fil med endelsen .json."));
            return;
        }
        try{
            WriteSafely(dialog.FileName,output=>{
                var bytes=System.Text.Encoding.UTF8.GetBytes(PaletteJson(usedColors));
                output.Write(bytes,0,bytes.Length);
            });
            status.Text="Farver gemt i "+dialog.FileName;
        }catch(Exception ex){Error("Kunne ikke eksportere farverne",ex);}
    }
    Window win;
    Image preview;
    Slider levels,simple,detail;
    CheckBox compare;
    Button save;
    TextBlock status;
    BitmapSource original,filtered;
    string file;
    bool held, configuring, importing;
    CancellationTokenSource pending;
    int opening;
    T Find<T>(string name) where T:class {return (T)win.FindName(name);}
    [STAThread] static int Main(string[] args){
        try{return Run(args);}
        catch(Exception ex){
            MessageBox.Show(Explain(ex),"Cutout kunne ikke fortsætte",MessageBoxButton.OK,MessageBoxImage.Error);
            return 1;
        }
    }
    static int Run(string[] args){
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var ui=new App();
        if(args.Length==1 && args[0]=="--test")return ui.Test();
        bool reporting=false;
        app.DispatcherUnhandledException+=(sender,e)=>{
            if(reporting)return;
            reporting=true;
            try{
                MessageBox.Show(Explain(e.Exception),"Uventet fejl i Cutout",MessageBoxButton.OK,MessageBoxImage.Error);
                e.Handled=true;
            }finally{reporting=false;}
        };
        if(!ui.Configure(args.Length>0?args[0]:null))return 0;
        app.MainWindow=ui.win;
        app.ShutdownMode=ShutdownMode.OnMainWindowClose;
        return app.Run(ui.win);
    }
    bool Configure(string path){
        var dialog=new App(true);
        if(win.IsVisible)dialog.win.Owner=win;
        dialog.CopySettings(this);
        if(path!=null)dialog.win.Loaded+=delegate{dialog.Load(path);};
        if(dialog.win.ShowDialog()!=true)return false;
        if(pending!=null)pending.Cancel();
        CopySettings(dialog);
        original=dialog.original;filtered=dialog.filtered;file=dialog.file;
        paletteState=dialog.paletteState;
        customColors=dialog.customColors;
        SetColors(dialog.usedColors);
        Find<StackPanel>("Empty").Visibility=Visibility.Collapsed;
        compare.IsEnabled=true;compare.IsChecked=false;
        save.IsEnabled=true;status.Text=dialog.status.Text;
        Show();
        return true;
    }
    void CopySettings(App other){
        importing=true;
        levels.Value=Step(other.levels);simple.Value=Step(other.simple);detail.Value=Step(other.detail);
        importing=false;
    }
    App(bool setup=false){
        configuring=setup;
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
            win=(Window)XamlReader.Load(stream);
        preview=Find<Image>("Preview");status=Find<TextBlock>("Status");
        levels=Find<Slider>("Levels"); simple=Find<Slider>("Simple"); detail=Find<Slider>("Detail");
        save=Find<Button>("Save"); compare=Find<CheckBox>("Compare");
        Find<ItemsControl>("Palette").AddHandler(Button.ClickEvent,new RoutedEventHandler(PaletteClick));
        Find<Button>("ExportColors").Click+=delegate{Attempt("Kunne ikke eksportere farverne",ExportColors);};
        foreach(var slider in new[]{levels,simple,detail}){
            slider.AddHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler(StartDrag),true);
            slider.PreviewMouseMove+=MoveDrag;
            slider.PreviewMouseLeftButtonUp+=EndDrag;
            slider.LostMouseCapture+=delegate{slider.Value=Step(slider);};
            slider.ValueChanged+=(sender,e)=>{
                if(RoundStep(e.OldValue)==RoundStep(e.NewValue))return;
                if(sender==levels)customColors=false;
                Update();
            };
        }
        Find<Button>("Reset").Click+=delegate{
            customColors=false;
            importing=true;
            levels.Value=5;simple.Value=5;detail.Value=2;
            importing=false;
            Update();
        };
        foreach(string name in new[]{"Open","Choose"})Find<Button>(name).Click+=delegate{Attempt("Kunne ikke vælge billede",Choose);};
        if(setup){
            win.Title="Cutout – Vælg billede og filterindstillinger";
            save.Content="OK – Anvend filter";
            save.IsDefault=true;
            save.Click+=delegate{win.DialogResult=true;};
            var cancel=Find<Button>("Cancel");
            cancel.Visibility=Visibility.Visible;cancel.IsCancel=true;
        }else save.Click+=delegate{Attempt("Kunne ikke gemme billedet",Save);};
        win.Closed+=delegate{opening++;if(pending!=null)pending.Cancel();};
        compare.Checked+=delegate{Show();};compare.Unchecked+=delegate{Show();};
        win.Drop+=(s,e)=>{var files=e.Data.GetData(DataFormats.FileDrop) as string[];if(files!=null && files.Length>0)Load(files[0]);};
        win.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Space && original!=null){held=true;Show();e.Handled=true;}
            if(Keyboard.Modifiers!=ModifierKeys.Control || e.IsRepeat)return;
            if(e.Key==Key.O)Attempt("Kunne ikke vælge billede",Choose);
            if(e.Key==Key.S && !configuring && save.IsEnabled)Attempt("Kunne ikke gemme billedet",Save);
        };
        win.PreviewKeyUp+=(s,e)=>{if(e.Key==Key.Space){held=false;Show();}};
        win.Deactivated+=delegate{held=false;Show();};
        Update();
    }
    static int RoundStep(double value){return (int)Math.Round(value,MidpointRounding.AwayFromZero);}
    static int Step(Slider slider){return RoundStep(slider.Value);}
    static void SetPosition(Slider slider,double x){
        var track=(Track)slider.Template.FindName("PART_Track",slider);
        double width=track.ActualWidth-track.Thumb.ActualWidth;
        if(width<=0)return;
        double fraction=(x-track.Thumb.ActualWidth/2)/width;
        slider.Value=slider.Minimum+Math.Max(0,Math.Min(1,fraction))*(slider.Maximum-slider.Minimum);
    }
    static void StartDrag(object sender,MouseButtonEventArgs e){
        if(e.ChangedButton!=MouseButton.Left)return;
        var slider=(Slider)sender;
        slider.Focus();
        if(!slider.CaptureMouse())return;
        e.Handled=true;
        SetPosition(slider,e.GetPosition((Track)slider.Template.FindName("PART_Track",slider)).X);
    }
    static void MoveDrag(object sender,MouseEventArgs e){
        var slider=(Slider)sender;
        if(!slider.IsMouseCaptured)return;
        if(e.LeftButton!=MouseButtonState.Pressed){slider.ReleaseMouseCapture();return;}
        SetPosition(slider,e.GetPosition((Track)slider.Template.FindName("PART_Track",slider)).X);
        e.Handled=true;
    }
    static void EndDrag(object sender,MouseButtonEventArgs e){
        var slider=(Slider)sender;
        if(!slider.IsMouseCaptured)return;
        slider.ReleaseMouseCapture();
        e.Handled=true;
    }
    void Choose(){
        if(!configuring){Configure(null);return;}
        var dialog=new OpenFileDialog{Filter="Billeder|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff|Alle filer|*.*"};
        if(dialog.ShowDialog(win)==true)Load(dialog.FileName);
    }
    // Avoid overlapping full-resolution buffers during rapid slider changes.
    static readonly SemaphoreSlim imageWork=new SemaphoreSlim(1,1);
    static void CheckSize(int width,int height){
        if(width<=0 || height<=0)throw new FileFormatException();
        if((long)width*height>64000000 || width>32767 || height>32767)
            throw new InvalidDataException("Billedet er for stort ("+width+" × "+height+" px). "+
                "Åbn en mindre kopi med højst 64 millioner pixels og højst 32.767 pixels på hver led.");
    }
    static BitmapSource Decode(Stream stream){
        var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
        var frame=decoder.Frames[0];
        CheckSize(frame.PixelWidth,frame.PixelHeight);
        using(var memory=new System.Runtime.MemoryFailPoint(32+(int)((long)frame.PixelWidth*frame.PixelHeight*24/1048576))){
            return ReadFrame(frame);
        }
    }
    static BitmapSource ReadFrame(BitmapFrame frame){
        int orientation=1;
        try{
            var meta=frame.Metadata as BitmapMetadata;
            if(meta!=null)orientation=Convert.ToInt32(meta.GetQuery(meta.Format=="tiff"?"/ifd/{ushort=274}":"/app1/ifd/{ushort=274}"));
        }catch(NotSupportedException){}catch(ArgumentException){}
        BitmapSource src=new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0);
        if(orientation>=2 && orientation<=8){
            var matrix=Matrix.Identity;
            if(orientation==2 || orientation==5 || orientation==7)matrix.Scale(-1,1);
            if(orientation==4)matrix.Scale(1,-1);
            if(orientation==3)matrix.Rotate(180);
            if(orientation==5 || orientation==8)matrix.Rotate(270);
            if(orientation==6 || orientation==7)matrix.Rotate(90);
            src=new TransformedBitmap(src,new MatrixTransform(matrix));
        }
        var cached=new CachedBitmap(src,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        cached.Freeze();return cached;
    }
    async void Load(string path){
        if(!configuring){Configure(path);return;}
        int id=++opening;
        if(pending!=null)pending.Cancel();
        save.IsEnabled=false;
        loading=true;
        status.Text="Åbner billede…";
        try{
            BitmapSource image;
            await imageWork.WaitAsync();
            try{
                if(id!=opening)return;
                image=await Task.Run(()=>{using(var input=File.OpenRead(path))return Decode(input);});
            }finally{imageWork.Release();}
            if(id!=opening)return;
            loading=false;
            file=path;original=image;filtered=null;
            customColors=false;
            SetColors(new List<int>());
            Find<StackPanel>("Empty").Visibility=Visibility.Collapsed;
            compare.IsEnabled=true;compare.IsChecked=false;
            Show();Update();
        }catch(Exception ex){
            if(id==opening){
                loading=false;
                Error("Kunne ikke åbne billedet",ex);
                Update();
            }
        }
    }
    bool loading;
    void Attempt(string title,Action action){
        try{action();}catch(Exception ex){Error(title,ex);}
    }
    static string Explain(Exception ex){
        if(ex is OutOfMemoryException || ex is OverflowException)
            return "Der er ikke nok hukommelse til billedet. Luk andre programmer, eller brug en mindre kopi.";
        if(ex is InvalidDataException || ex is InvalidOperationException)return ex.Message;
        if(ex is FileNotFoundException || ex is DirectoryNotFoundException)
            return "Filen eller mappen findes ikke længere. Vælg en anden placering.";
        if(ex is PathTooLongException)return "Stien er for lang. Vælg et kortere navn eller en anden mappe.";
        if(ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
            return "Adgang nægtet. Kontrollér filens rettigheder, eller vælg en anden mappe.";
        if(ex is FileFormatException || ex is NotSupportedException)
            return "Filen er beskadiget, eller formatet understøttes ikke. Prøv en gyldig JPG-, PNG-, BMP- eller TIFF-fil.";
        int code=ex.HResult & 65535;
        if(code==112 || code==39)return "Der er ikke plads på drevet. Frigør plads, eller vælg et andet drev.";
        if(code==32 || code==33)return "Filen er i brug. Luk den i andre programmer, eller vælg et andet filnavn.";
        if(ex is IOException)return "Kunne ikke læse eller skrive filen. Kontrollér drevet og filens placering.\n\n"+ex.Message;
        return "Prøv igen. Hvis fejlen fortsætter, kan du genstarte Cutout.\n\n"+ex.Message;
    }
    void Error(string title,Exception ex){
        status.Text=title;
        MessageBox.Show(win,Explain(ex),title,MessageBoxButton.OK,MessageBoxImage.Warning);
    }
    void Show(){preview.Source=held || compare.IsChecked==true?original:filtered??original;}
    async void Update(){
        int n=Step(levels),s=Step(simple),f=Step(detail);
        Find<TextBlock>("N").Text=n.ToString();Find<TextBlock>("S").Text=s.ToString();Find<TextBlock>("F").Text=f.ToString();
        if(original==null || importing || loading)return;
        if(pending!=null)pending.Cancel();
        var job=pending=new CancellationTokenSource();
        var token=job.Token;
        var src=original;
        save.IsEnabled=false;status.Text="Beregner filter…";
        try{
            await Task.Delay(130,token);
            var colors=new List<int>();
            var state=customColors?paletteState:new Filter.PaletteState();
            BitmapSource result;
            await imageWork.WaitAsync(token);
            try{
                result=await Task.Run(()=>Filter.Apply(src,n,s,f,token,colors,state),token);
            }finally{imageWork.Release();}
            if(token.IsCancellationRequested)return;
            paletteState=state;
            SetColors(colors);
            filtered=result;Show();save.IsEnabled=true;
            status.Text=Path.GetFileName(file)+"     "+src.PixelWidth+" × "+src.PixelHeight+" px";
        }catch(Exception ex){
            if(!token.IsCancellationRequested){
                filtered=null;
                SetColors(new List<int>());
                Show();
                Error("Filteret kunne ikke anvendes",ex);
            }
        }
        finally{if(pending==job)pending=null;job.Dispose();}
    }
    static void Encode(BitmapSource image,Stream output){
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));png.Save(output);
    }
    static void WriteSafely(string target,Action<Stream> write){
        string temp=Path.Combine(Path.GetDirectoryName(target),Path.GetRandomFileName());
        bool created=false;
        try{
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                created=true;
                write(output);
                output.Flush(true);
            }
            if(File.Exists(target))File.Replace(temp,target,null);
            else File.Move(temp,target);
            created=false;
        }finally{
            if(created)File.Delete(temp);
        }
    }
    void Save(){
        var dialog=new SaveFileDialog{Filter="PNG-billede|*.png",FileName=Path.GetFileNameWithoutExtension(file)+"-cutout.png",DefaultExt=".png"};
        if(dialog.ShowDialog(win)!=true)return;
        try{
            if(String.Equals(Path.GetFullPath(file),dialog.FileName,StringComparison.OrdinalIgnoreCase)
               || !String.Equals(Path.GetExtension(dialog.FileName),".png",StringComparison.OrdinalIgnoreCase)){
                Error("Kunne ikke gemme billedet",new InvalidOperationException("Vælg et andet filnavn med endelsen .png for at bevare originalen."));return;
            }
            WriteSafely(dialog.FileName,output=>Encode(filtered,output));
            status.Text="Gemt som "+dialog.FileName;
        }catch(Exception ex){Error("Kunne ikke gemme billedet",ex);}
    }
    int Test(){
        CheckSize(8000,8000);
        try{CheckSize(8001,8000);return 19;}catch(InvalidDataException){}
        try{CheckSize(int.MaxValue,int.MaxValue);return 20;}catch(InvalidDataException){}
        try{Decode(new MemoryStream(new byte[]{1,2,3}));return 21;}
        catch(Exception ex){if(!Explain(ex).Contains("format"))return 22;}
        string target=Path.GetTempFileName();
        try{
            File.WriteAllText(target,"original");
            try{
                WriteSafely(target,stream=>{stream.WriteByte(0);throw new IOException();});
                return 23;
            }catch(IOException){}
            if(File.ReadAllText(target)!="original")return 24;
            WriteSafely(target,stream=>stream.WriteByte(42));
            if(File.ReadAllBytes(target)[0]!=42)return 25;
        }finally{File.Delete(target);}
        var json=PaletteJson(new List<int>{0xff0000,0x0000fe});
        var rows=new JavaScriptSerializer().Deserialize<Dictionary<string,object>[]>(json);
        if(rows.Length!=2 || (string)rows[0]["hex"]!="#FF0000" || !(bool)rows[0]["exactMatch"]
            || (string)rows[1]["cssName"]!="Blue" || (bool)rows[1]["exactMatch"]
            || (int)((Dictionary<string,object>)rows[1]["rgb"])["b"]!=254)return 15;
        if(new Swatch(0xff0000).Label!="Red" || new Swatch(0xfe0000).Label!="≈ Red" ||
           new Swatch(0x0000ff).Hex!="#0000FF")return 11;
        SetColors(new List<int>{0xff0000,0x0000ff});
        var setup=new App(true);
        setup.levels.Value=7;setup.simple.Value=2;setup.detail.Value=3;
        CopySettings(setup);
        if(levels.Value!=7 || simple.Value!=2 || detail.Value!=3 ||
           !setup.save.IsDefault || setup.save.IsEnabled || !setup.Find<Button>("Cancel").IsCancel)return 7;
        ((FrameworkElement)win.Content).Measure(new Size(1080,730));
        ((FrameworkElement)win.Content).Arrange(new Rect(0,0,1080,730));
        if(Find<Button>("Choose").ActualWidth<50 || levels.ActualWidth<100)return 5;
        string copied=null;
        copyText=value=>copied=value;
        var palette=Find<ItemsControl>("Palette");
        foreach(var item in palette.Items){
            var row=palette.ItemContainerGenerator.ContainerFromItem(item);
            var panel=(DockPanel)VisualTreeHelper.GetChild(row,0);
            var button=(Button)panel.Children[1];
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
            if(copied!=((Swatch)item).Hex)return 13;
        }
        if(copied!="#0000FF")return 14;
        customColors=true;
        simple.Value=6;detail.Value=2;
        if(!customColors)return 16;
        levels.Value=4;
        if(customColors)return 17;
        var twoTone=new int[400*100];
        for(int i=0;i<twoTone.Length;i++)twoTone[i]=i%400<200?0x7fff0000:unchecked((int)0xff0000ff);
        var testImage=BitmapSource.Create(400,100,96,96,PixelFormats.Bgra32,null,twoTone,1600);
        testImage.Freeze();
        var state=new Filter.PaletteState();
        Filter.Apply(testImage,2,0,3,CancellationToken.None,null,state);
        state=state.Replace(0xff0000,0x123456);
        foreach(int edge in new[]{0,5,10}){
            var actual=new List<int>();
            var edited=Filter.Apply(testImage,2,edge,3-edge/5,CancellationToken.None,actual,state);
            edited.CopyPixels(twoTone,1600,0);
            if(twoTone[10]!=0x7f123456 || twoTone[390]!=unchecked((int)0xff0000ff)
                || !actual.Contains(0x123456) || actual.Contains(0xff0000))return 18;
        }
        for(int pass=0;pass<50;pass++){
            foreach(var slider in new[]{levels,simple,detail}){
                var track=(Track)slider.Template.FindName("PART_Track",slider);
                for(int i=0;i<=100;i++){
                    double t=(pass%2==0?i:100-i)/100.0;
                    SetPosition(slider,track.Thumb.ActualWidth/2+t*(track.ActualWidth-track.Thumb.ActualWidth));
                    if(Math.Abs(slider.Value-(slider.Minimum+t*(slider.Maximum-slider.Minimum)))>.0001)return 8;
                }
                slider.Value=Step(slider);
            }
        }
        if(Find<TextBlock>("F").Text!="1")return 9;
        int w=801,h=400;
        var data=new int[w*h];
        for(int i=0;i<data.Length;i++)data[i]=((i%3)*127<<24)|((i*179)&0xffffff);
        var src=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,data,w*4);
        src.Freeze();
        using(var jpeg=new MemoryStream()){
            var encoder=new JpegBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(src));encoder.Save(jpeg);jpeg.Position=0;
            var photo=Decode(jpeg);
            jpeg.Close();
            var processed=Task.Run(()=>Filter.Apply(photo,5,5,2,CancellationToken.None)).Result;
            if(!processed.IsFrozen || processed.PixelWidth!=w)return 6;
            var middle=new int[data.Length];
            processed.CopyPixels(middle,w*4,0);
            foreach(int fidelity in new[]{1,3}){
                var other=new int[data.Length];
                Filter.Apply(photo,5,5,fidelity,CancellationToken.None).CopyPixels(other,w*4,0);
                int changed=0;
                for(int i=0;i<other.Length;i++)if(other[i]!=middle[i])changed++;
                if(changed<100)return 10;
            }
        }
        foreach(int s in new[]{0,5,10}){
            int n=s==0?2:s==5?5:8;
            var used=new List<int>();
            var result=Filter.Apply(src,n,s,3-s/5,CancellationToken.None,used);
            using(var stream=new MemoryStream()){
                Encode(result,stream);stream.Position=0;
                var read=Decode(stream);
                if(read.PixelWidth!=w || read.PixelHeight!=h)return 2;
                var px=new int[data.Length];read.CopyPixels(px,w*4,0);
                var colors=new System.Collections.Generic.HashSet<int>();
                for(int i=0;i<px.Length;i++){
                    if((px[i]>>24)!=(data[i]>>24))return 3;
                    if((px[i]>>24)!=0)colors.Add(px[i]&0xffffff);
                }
                if(colors.Count>n || colors.Count<2)return 4;
                if(used.Count!=colors.Count || !colors.SetEquals(used))return 12;
            }
        }
        return 0;
    }
}



