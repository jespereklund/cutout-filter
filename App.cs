using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

class App {
    public class Swatch {
        public SolidColorBrush Sample {get;private set;}
        public string Hex {get;private set;}
        public string Label {get;private set;}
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
                Label=(distance==0?"":"≈ ")+pair.Key;
            }
        }
    }
    List<int> usedColors=new List<int>();
    void SetColors(List<int> colors){
        usedColors=colors;
        Find<ItemsControl>("Palette").ItemsSource=colors.ConvertAll(rgb=>new Swatch(rgb));
        Find<StackPanel>("PalettePanel").Visibility=colors.Count==0?Visibility.Collapsed:Visibility.Visible;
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
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var ui=new App();
        if(args.Length==1 && args[0]=="--test")return ui.Test();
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
        foreach(var slider in new[]{levels,simple,detail}){
            slider.AddHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler(StartDrag),true);
            slider.PreviewMouseMove+=MoveDrag;
            slider.PreviewMouseLeftButtonUp+=EndDrag;
            slider.LostMouseCapture+=delegate{slider.Value=Step(slider);};
            slider.ValueChanged+=(sender,e)=>{
                if(RoundStep(e.OldValue)!=RoundStep(e.NewValue))Update();
            };
        }
        Find<Button>("Reset").Click+=delegate{levels.Value=5;simple.Value=5;detail.Value=2;};
        foreach(string name in new[]{"Open","Choose"})Find<Button>(name).Click+=delegate{Choose();};
        if(setup){
            win.Title="Cutout – Vælg billede og filterindstillinger";
            save.Content="OK – Anvend filter";
            save.IsDefault=true;
            save.Click+=delegate{win.DialogResult=true;};
            var cancel=Find<Button>("Cancel");
            cancel.Visibility=Visibility.Visible;cancel.IsCancel=true;
            win.Closed+=delegate{opening++;if(pending!=null)pending.Cancel();};
        }else save.Click+=delegate{Save();};
        compare.Checked+=delegate{Show();};compare.Unchecked+=delegate{Show();};
        win.Drop+=(s,e)=>{var files=e.Data.GetData(DataFormats.FileDrop) as string[];if(files!=null && files.Length>0)Load(files[0]);};
        win.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Space && original!=null){held=true;Show();e.Handled=true;}
            if(Keyboard.Modifiers!=ModifierKeys.Control || e.IsRepeat)return;
            if(e.Key==Key.O)Choose();
            if(e.Key==Key.S && !configuring && save.IsEnabled)Save();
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
    static BitmapSource Decode(Stream stream){
        var frame=BitmapFrame.Create(stream,BitmapCreateOptions.IgnoreImageCache,BitmapCacheOption.OnLoad);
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
        src.Freeze();return src;
    }
    async void Load(string path){
        if(!configuring){Configure(path);return;}
        int id=++opening;
        if(pending!=null)pending.Cancel();
        save.IsEnabled=false;
        loading=true;
        status.Text="Åbner billede…";
        try{
            var image=await Task.Run(()=>{using(var input=File.OpenRead(path))return Decode(input);});
            if(id!=opening)return;
            loading=false;
            file=path;original=image;filtered=null;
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
    void Error(string title,Exception ex){
        status.Text=title;
        MessageBox.Show(win,ex.Message,title,MessageBoxButton.OK,MessageBoxImage.Warning);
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
            var result=await Task.Run(()=>Filter.Apply(src,n,s,f,token,colors),token);
            if(token.IsCancellationRequested)return;
            SetColors(colors);
            filtered=result;Show();save.IsEnabled=true;
            status.Text=Path.GetFileName(file)+"     "+src.PixelWidth+" × "+src.PixelHeight+" px";
        }catch(OperationCanceledException){}catch(Exception ex){if(!token.IsCancellationRequested)Error("Filteret kunne ikke anvendes",ex);}
        finally{if(pending==job)pending=null;job.Dispose();}
    }
    static void Encode(BitmapSource image,Stream output){
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));png.Save(output);
    }
    void Save(){
        var dialog=new SaveFileDialog{Filter="PNG-billede|*.png",FileName=Path.GetFileNameWithoutExtension(file)+"-cutout.png",DefaultExt=".png"};
        if(dialog.ShowDialog(win)!=true)return;
        try{
            if(String.Equals(Path.GetFullPath(file),dialog.FileName,StringComparison.OrdinalIgnoreCase)){
                status.Text="Vælg et andet filnavn for at bevare originalen.";return;
            }
            using(var output=new MemoryStream()){
                Encode(filtered,output);File.WriteAllBytes(dialog.FileName,output.ToArray());
            }
            status.Text="Gemt som "+dialog.FileName;
        }catch(Exception ex){Error("Kunne ikke gemme billedet",ex);}
    }
    int Test(){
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



