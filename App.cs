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
	// Farvefeltet viser den præcise RGB-værdi. Kun navnet kan være en tilnærmelse.
	public class Swatch {
		public SolidColorBrush Sample {get;private set;}
		public string Hex {get;private set;}
		public string CssName {get;private set;}
		public bool ExactMatch {get;private set;}
		public int Number {get;set;}
		public string Label {get{return (Number>0?Number+"  ":"")+(ExactMatch?"":"≈ ")+CssName;}}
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
	// Testene kan erstatte kopieringen, så de ikke ændrer brugerens udklipsholder.
	Action<string> copyText=Clipboard.SetText;
	int copyVersion;
	Filter.PaletteState paletteState;
	bool customColors;
	static readonly Random random=new Random();
	sealed class DialogOwner : Forms.IWin32Window {
		public IntPtr Handle {get;private set;}
		public DialogOwner(Window window){Handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;}
	}
	Window GrayDialog(byte initial,out Slider control){
		var panel=new StackPanel{Margin=new Thickness(20)};
		var dialog=new Window{Title="Choose a shade of gray",Content=panel,Width=360,
			SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
			WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=win.Background,Foreground=win.Foreground,
			FontSize=14};
		dialog.Resources.MergedDictionaries.Add(win.Resources);
		var label=new TextBlock{VerticalAlignment=VerticalAlignment.Center};
		var sample=new Border{Width=64,Height=36,CornerRadius=new CornerRadius(5),Margin=new Thickness(0,0,14,0)};
		panel.Children.Add(new StackPanel{Orientation=Orientation.Horizontal,Children={sample,label}});
		panel.Children.Add(new Border{Height=12,CornerRadius=new CornerRadius(3),Margin=new Thickness(5,18,5,0),
			Background=new LinearGradientBrush(Colors.Black,Colors.White,0)});
		var slider=new Slider{Minimum=0,Maximum=255,Value=initial,TickFrequency=1,IsSnapToTickEnabled=true,
			SmallChange=1,LargeChange=10,IsMoveToPointEnabled=true,Margin=new Thickness(0,3,0,18)};
		System.Windows.Automation.AutomationProperties.SetName(slider,"Gray level from black to white");
		panel.Children.Add(slider);
		Action refresh=delegate{
			byte v=(byte)Step(slider);
			sample.Background=new SolidColorBrush(Color.FromRgb(v,v,v));
			label.Text="Gray level "+v+" / 255     #"+(v*0x010101).ToString("X6");
		};
		slider.ValueChanged+=delegate{refresh();};
		refresh();
		var cancel=new Button{Content="Cancel",IsCancel=true,Margin=new Thickness(0,0,10,0)};
		var ok=new Button{Content="OK",IsDefault=true,MinWidth=80};
		ok.Click+=delegate{dialog.DialogResult=true;};
		panel.Children.Add(new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,ok}});
		dialog.Loaded+=delegate{slider.Focus();};
		control=slider;
		return dialog;
	}
	int PickGray(byte initial){
		Slider slider;
		var dialog=GrayDialog(initial,out slider);
		dialog.Owner=win;
		return (dialog.ShowDialog()==true?Step(slider):initial)*0x010101;
	}
	void EditColor(Swatch swatch){
		if(!save.IsEnabled || paletteState==null || contourBox.IsChecked==true)return;
		var c=swatch.Sample.Color;
		int before=(c.R<<16)|(c.G<<8)|c.B,after;
		bool gray=bw.IsChecked==true;
		if(gray)after=PickGray(c.R);
		else{
			using(var picker=new Forms.ColorDialog()){
				picker.FullOpen=true;
				picker.Color=System.Drawing.Color.FromArgb(c.R,c.G,c.B);
				if(picker.ShowDialog(new DialogOwner(win))!=Forms.DialogResult.OK)return;
				after=picker.Color.ToArgb()&0xffffff;
			}
		}
		if(before==after)return;
		ApplyPalette(paletteState.Replace(before,after,gray));
	}
	void ApplyPalette(Filter.PaletteState palette){
		paletteState=palette;
		customColors=true;
		compare.IsChecked=false;
		Update();
	}
	async void PaletteClick(object sender,RoutedEventArgs e){
		var button=e.OriginalSource as Button;
		var color=button==null?null:button.DataContext as Swatch;
		if(color==null)return;
		if((string)button.Tag=="Edit"){
			try{EditColor(color);}catch(Exception ex){Error("Could not change the color",ex);}
			return;
		}
		// Et tidligere klik må ikke fjerne bekræftelsen for en nyere kopiering.
		int version=++copyVersion;
		var feedback=Find<TextBlock>("CopyStatus");
		try{
			copyText(color.Hex);
			feedback.Text=color.Hex+" copied";
		}catch(Exception ex){
			Error("Could not copy to the clipboard",ex);
		}
		await Task.Delay(2000);
		if(version==copyVersion)feedback.Text="";
	}
	void SetColors(List<int> colors){
		Find<TextBlock>("CopyStatus").Text="";
		usedColors=colors;
		UpdateRandomButton();
		int number=0;
		Find<ItemsControl>("Palette").ItemsSource=colors.ConvertAll(rgb=>new Swatch(rgb){Number=marks==null?0:++number});
		Find<StackPanel>("PalettePanel").Visibility=colors.Count==0?Visibility.Collapsed:Visibility.Visible;
	}
	// Gem CSS-navnet uden ≈, så andre programmer kan læse det direkte. Feltet exactMatch angiver præcisionen.
	static string PaletteJson(List<int> colors){
		var serializer=new JavaScriptSerializer();
		int number=0;
		var rows=colors.ConvertAll(value=>{
			var swatch=new Swatch(value);
			var c=swatch.Sample.Color;
			return serializer.Serialize(new {
				number=++number, hex=swatch.Hex, rgb=new {r=c.R,g=c.G,b=c.B},
				cssName=swatch.CssName, exactMatch=swatch.ExactMatch
			});
		});
		return "[\n  "+string.Join(",\n  ",rows)+"\n]\n";
	}
	void ExportColors(){
		if(!save.IsEnabled || usedColors.Count==0)return;
		var dialog=new SaveFileDialog{
			Title="Export colors as JSON",Filter="JSON file|*.json",DefaultExt=".json",
			FileName=Path.GetFileNameWithoutExtension(file)+"-colors.json"
		};
		if(dialog.ShowDialog(win)!=true)return;
		if(!string.Equals(Path.GetExtension(dialog.FileName),".json",StringComparison.OrdinalIgnoreCase)
			|| string.Equals(Path.GetFullPath(file),dialog.FileName,StringComparison.OrdinalIgnoreCase)){
			Error("Could not save the colors",new InvalidOperationException("Choose a new file name ending in .json."));
			return;
		}
		try{
			WriteSafely(dialog.FileName,output=>{
				var bytes=System.Text.Encoding.UTF8.GetBytes(PaletteJson(usedColors));
				output.Write(bytes,0,bytes.Length);
			});
			status.Text="Colors saved to "+dialog.FileName;
		}catch(Exception ex){Error("Could not export the colors",ex);}
	}
	Window win;
	Image preview;
	Slider levels,simple,detail;
	CheckBox compare,bw;
	CheckBox contourBox,numbers;
	List<Filter.NumberMark> marks;
	NumberLayer numberLayer;
	Button save;
	TextBlock status;
	BitmapSource original,filtered;
	bool filteredIsContour;
	BitmapSource contourSource,contourPreview;
	CancellationTokenSource resizing;
	string file;
	bool held, configuring, importing;
	CancellationTokenSource pending;
	int opening;
	T Find<T>(string name) where T:class {return (T)win.FindName(name);}
	[STAThread] static int Main(string[] args){
		try{return Run(args);}
		catch(Exception ex){
			MessageBox.Show(Explain(ex),"Cutout could not continue",MessageBoxButton.OK,MessageBoxImage.Error);
			return 1;
		}
	}
	static int Run(string[] args){
		var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
		var ui=new App();
		if(args.Length==1 && args[0]=="--test")return (int)ui.Test();
		bool reporting=false;
		app.DispatcherUnhandledException+=(sender,e)=>{
			if(reporting)return;
			reporting=true;
			try{
				MessageBox.Show(Explain(e.Exception),"Unexpected error in Cutout",MessageBoxButton.OK,MessageBoxImage.Error);
				e.Handled=true;
			}finally{reporting=false;}
		};
		if(!ui.Configure(args.Length>0?args[0]:null))return 0;
		app.MainWindow=ui.win;
		app.ShutdownMode=ShutdownMode.OnMainWindowClose;
		return app.Run(ui.win);
	}
	// Dialogen arbejder med sit eget billede og sin egen palet. Først ved OK overtager hovedvinduet resultatet.
	bool Configure(string path){
		var dialog=new App(true);
		if(win.IsVisible)dialog.win.Owner=win;
		dialog.CopySettings(this);
		if(path!=null)dialog.win.Loaded+=delegate{dialog.Load(path);};
		if(dialog.win.ShowDialog()!=true)return false;
		if(pending!=null)pending.Cancel();
		CopySettings(dialog);
		original=dialog.original;filtered=dialog.filtered;file=dialog.file;
		filteredIsContour=dialog.filteredIsContour;
		marks=dialog.marks;
		paletteState=dialog.paletteState;
		customColors=dialog.customColors;
		SetColors(dialog.usedColors);
		Find<StackPanel>("Empty").Visibility=Visibility.Collapsed;
		compare.IsEnabled=true;compare.IsChecked=false;
		save.IsEnabled=true;status.Text=dialog.status.Text;
		Show();
		return true;
	}
	// Under kopieringen opdateres tallene ved skyderne uden at starte tre separate filterberegninger.
	void CopySettings(App other){
		importing=true;
		Find<Expander>("PaletteExpander").IsExpanded=other.Find<Expander>("PaletteExpander").IsExpanded;
		bw.IsChecked=other.bw.IsChecked;
		contourBox.IsChecked=other.contourBox.IsChecked;
		numbers.IsChecked=other.numbers.IsChecked;
		levels.Value=Step(other.levels);simple.Value=other.simple.Value;detail.Value=other.detail.Value;
		importing=false;
	}
	App(bool setup=false){
		configuring=setup;
		using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
			win=(Window)XamlReader.Load(stream);
		preview=Find<Image>("Preview");status=Find<TextBlock>("Status");
		numberLayer=new NumberLayer(this);
		((Grid)preview.Parent).Children.Add(numberLayer);
		((Grid)preview.Parent).SizeChanged+=delegate{if(filteredIsContour)Show();};
		levels=Find<Slider>("Levels"); simple=Find<Slider>("Simple"); detail=Find<Slider>("Detail");
		save=Find<Button>("Save"); compare=Find<CheckBox>("Compare");
		bw=Find<CheckBox>("BW");
		contourBox=Find<CheckBox>("Contour");
		numbers=Find<CheckBox>("Numbers");
		numbers.Checked+=ChangeMode;
		numbers.Unchecked+=ChangeMode;
		contourBox.Checked+=ChangeMode;
		contourBox.Unchecked+=ChangeMode;
		bw.Checked+=ChangeMode;
		bw.Unchecked+=ChangeMode;
		Find<ItemsControl>("Palette").AddHandler(Button.ClickEvent,new RoutedEventHandler(PaletteClick));
		Find<Button>("ExportColors").Click+=delegate{Attempt("Could not export the colors",ExportColors);};
		foreach(var slider in new[]{levels,simple,detail}){
			slider.AddHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler(StartDrag),true);
			slider.PreviewMouseMove+=MoveDrag;
			slider.PreviewMouseLeftButtonUp+=EndDrag;
			if(slider==levels)levels.LostMouseCapture+=delegate{levels.Value=Step(levels);};
			slider.ValueChanged+=(sender,e)=>{
				// Kun antallet af farveniveauer skal være et heltal.
				if(sender==levels && RoundStep(e.OldValue)==RoundStep(e.NewValue))return;
				if(sender==levels)customColors=false;
				Update();
			};
		}
		Find<Button>("Randomize").Click+=delegate{
			ApplyPalette(paletteState.Randomize(random,bw.IsChecked==true));
		};
		save.IsEnabledChanged+=delegate{UpdateRandomButton();};
		Find<Button>("Reset").Click+=delegate{
			customColors=false;
			importing=true;
			levels.Value=5;simple.Value=5;detail.Value=2;bw.IsChecked=false;
			contourBox.IsChecked=false;
			numbers.IsChecked=false;
			importing=false;
			Update();
		};
		foreach(string name in new[]{"Open","Choose"})Find<Button>(name).Click+=delegate{Attempt("Could not select an image",Choose);};
		if(setup){
			win.Title="Cutout – Choose an image and adjust filter settings";
			save.Content="Apply filter";
			save.IsDefault=true;
			save.Click+=delegate{win.DialogResult=true;};
			var cancel=Find<Button>("Cancel");
			cancel.Visibility=Visibility.Visible;cancel.IsCancel=true;
		}else save.Click+=delegate{Attempt("Could not save the image",Save);};
		win.Closed+=delegate{opening++;if(pending!=null)pending.Cancel();if(resizing!=null)resizing.Cancel();};
		compare.Checked+=delegate{Show();};compare.Unchecked+=delegate{Show();};
		win.Drop+=(s,e)=>{var files=e.Data.GetData(DataFormats.FileDrop) as string[];if(files!=null && files.Length>0)Load(files[0]);};
		win.PreviewKeyDown+=(s,e)=>{
			if(e.Key==Key.Space && original!=null && e.OriginalSource!=numbers && e.OriginalSource!=contourBox && e.OriginalSource!=bw && !(e.OriginalSource is ToggleButton && ((ToggleButton)e.OriginalSource).TemplatedParent is Expander)){held=true;Show();e.Handled=true;}
			if(Keyboard.Modifiers!=ModifierKeys.Control || e.IsRepeat)return;
			if(e.Key==Key.O)Attempt("Could not select an image",Choose);
			if(e.Key==Key.S && !configuring && save.IsEnabled)Attempt("Could not save the image",Save);
		};
		win.PreviewKeyUp+=(s,e)=>{if(e.Key==Key.Space){held=false;Show();}};
		win.Deactivated+=delegate{held=false;Show();};
		Update();
	}
	void UpdateRandomButton(){
		var button=Find<Button>("Randomize");
		button.Content=bw.IsChecked==true?"Randomize shades of gray":"Randomize colors";
		button.IsEnabled=save.IsEnabled && usedColors.Count>0 && contourBox.IsChecked!=true;
		button.Opacity=button.IsEnabled?1:0.5;
	}
	void ChangeMode(object sender,RoutedEventArgs e){
		UpdateRandomButton();
		if(importing)return;
		compare.IsChecked=false;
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
		var dialog=new OpenFileDialog{Title="Open image",Filter="Images|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff|All files|*.*"};
		if(dialog.ShowDialog(win)==true)Load(dialog.FileName);
	}
	// Kun én indlæsning eller filterberegning må bruge hukommelse til et billede i fuld størrelse ad gangen.
	static readonly SemaphoreSlim imageWork=new SemaphoreSlim(1,1);
	static void CheckSize(int width,int height){
		if(width<=0 || height<=0)throw new FileFormatException();
		if((long)width*height>64000000 || width>32767 || height>32767)
			throw new InvalidDataException("The image is too large ("+width+" × "+height+" px). "+
				"Open a smaller copy with at most 64 million pixels and no more than 32,767 pixels on either side.");
	}
	static BitmapSource Decode(Stream stream){
		// Læs målene før afkodning. Selv en lille komprimeret fil kan fylde meget som rå pixels.
		var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
		var frame=decoder.Frames[0];
		CheckSize(frame.PixelWidth,frame.PixelHeight);
		// Anslå plads til flere samtidige pixelbuffere og 32 MB ekstra til billedbehandlingen.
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
		// Kameraet kan gemme billedets retning i EXIF. Anvend spejling og rotation før filtrering.
		if(orientation>=2 && orientation<=8){
			var matrix=Matrix.Identity;
			if(orientation==2 || orientation==5 || orientation==7)matrix.Scale(-1,1);
			if(orientation==4)matrix.Scale(1,-1);
			if(orientation==3)matrix.Rotate(180);
			if(orientation==5 || orientation==8)matrix.Rotate(270);
			if(orientation==6 || orientation==7)matrix.Rotate(90);
			src=new TransformedBitmap(src,new MatrixTransform(matrix));
		}
		// Indlæs alle pixels, før filen lukkes. Freeze gør billedet tilgængeligt på tværs af tråde.
		var cached=new CachedBitmap(src,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
		cached.Freeze();return cached;
	}
	async void Load(string path){
		if(!configuring){Configure(path);return;}
		// Hvis brugeren åbner en ny fil under indlæsningen, må kun det seneste resultat vises.
		int id=++opening;
		if(pending!=null)pending.Cancel();
		save.IsEnabled=false;
		loading=true;
		status.Text="Opening image…";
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
				Error("Could not open the image",ex);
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
			return "There is not enough memory to open this image. Close other apps or use a smaller copy.";
		if(ex is InvalidDataException || ex is InvalidOperationException)return ex.Message;
		if(ex is FileNotFoundException || ex is DirectoryNotFoundException)
			return "The file or folder no longer exists. Choose another location.";
		if(ex is PathTooLongException)return "The path is too long. Choose a shorter name or another folder.";
		if(ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
			return "Access denied. Check the file permissions or choose another folder.";
		if(ex is FileFormatException || ex is NotSupportedException)
			return "The file is damaged or its format is unsupported. Try a valid JPG, PNG, BMP, or TIFF file.";
		int code=ex.HResult & 65535;
		if(code==112 || code==39)return "The drive is full. Free up space or choose another drive.";
		if(code==32 || code==33)return "The file is in use. Close it in other apps or choose another file name.";
		if(ex is IOException)return "Could not read or write the file. Check the drive and file location.\n\n"+ex.Message;
		return "Try again. If the problem persists, restart Cutout.\n\n"+ex.Message;
	}
	void Error(string title,Exception ex){
		status.Text=title;
		MessageBox.Show(win,Explain(ex),title,MessageBoxButton.OK,MessageBoxImage.Warning);
	}
	// Bevar en hvid pixel, hvis bare én del af konturen rammer den i den lille visning.
	static BitmapSource ReduceContour(BitmapSource source,int w,int h,CancellationToken token){
		int width=source.PixelWidth,height=source.PixelHeight;
		int[] xMap=new int[width];
		for(int x=0;x<width;x++)xMap[x]=x*w/width;
		byte[] mask=new byte[w*h];
		int[] strip=new int[width*Math.Min(64,height)];
		for(int top=0;top<height;top+=64){
			token.ThrowIfCancellationRequested();
			int rows=Math.Min(64,height-top);
			source.CopyPixels(new Int32Rect(0,top,width,rows),strip,width*4,0);
			for(int y=0;y<rows;y++){
				int dest=(top+y)*h/height*w;
				for(int x=0;x<width;x++)
					if(strip[y*width+x]==-1)mask[dest+xMap[x]]=255;
			}
		}
		var result=BitmapSource.Create(w,h,96,96,PixelFormats.Gray8,null,mask,w);
		result.Freeze();
		return result;
	}
	// Tegn i skærmens koordinater, så små cifre ikke forsvinder ved nedskalering.
	class NumberLayer : FrameworkElement {
		readonly App app;
		public NumberLayer(App owner){app=owner;IsHitTestVisible=false;}
		protected override void OnRender(DrawingContext dc){
			var source=app.filtered;
			if(source==null || app.marks==null || app.held || app.compare.IsChecked==true)return;
			double scale=Math.Min(ActualWidth/source.Width,ActualHeight/source.Height);
			double w=source.Width*scale,h=source.Height*scale;
			dc.PushTransform(new TranslateTransform((ActualWidth-w)/2,(ActualHeight-h)/2));
			app.DrawNumbers(dc,w,h);
			dc.Pop();
		}
	}
	void DrawNumbers(DrawingContext dc,double w,double h){
		if(w<=0 || h<=0)return;
		var digits=new Geometry[usedColors.Count];
		var face=new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
		var outline=new Pen(Brushes.Black,1.6){LineJoin=PenLineJoin.Round};
		outline.Freeze();
		dc.PushClip(new RectangleGeometry(new Rect(0,0,w,h)));
		foreach(var mark in marks){
			int index=mark.Number-1;
			if(digits[index]==null){
				var text=new FormattedText(mark.Number.ToString(),System.Globalization.CultureInfo.InvariantCulture,
					FlowDirection.LeftToRight,face,10,Brushes.White,1.0);
				digits[index]=text.BuildGeometry(new Point());
				digits[index].Freeze();
			}
			var glyph=digits[index];
			var bounds=glyph.Bounds;
			double x=(mark.X+.5)*w/filtered.PixelWidth-bounds.Width/2;
			double y=(mark.Y+.5)*h/filtered.PixelHeight-bounds.Height/2;
			x=Math.Max(1,Math.Min(w-bounds.Width-1,x));
			y=Math.Max(1,Math.Min(h-bounds.Height-1,y));
			dc.PushTransform(new TranslateTransform(Math.Round(x)-bounds.X,Math.Round(y)-bounds.Y));
			dc.DrawGeometry(null,outline,glyph);
			dc.DrawGeometry(Brushes.White,null,glyph);
			dc.Pop();
		}
		dc.Pop();
	}
	BitmapSource ExportImage(){
		if(marks==null || marks.Count==0)return filtered;
		int w=filtered.PixelWidth,h=filtered.PixelHeight;
		var visual=new DrawingVisual();
		using(var dc=visual.RenderOpen()){
			dc.DrawImage(filtered,new Rect(0,0,w,h));
			DrawNumbers(dc,w,h);
		}
		var output=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
		output.Render(visual);
		return output;
	}
	async void Show(){
		numberLayer.InvalidateVisual();
		if(resizing!=null)resizing.Cancel();
		if(contourSource!=filtered){contourSource=null;contourPreview=null;}
		bool showFilter=!held && compare.IsChecked!=true && filtered!=null;
		bool contour=showFilter && filteredIsContour;
		RenderOptions.SetBitmapScalingMode(preview,contour?BitmapScalingMode.NearestNeighbor:BitmapScalingMode.HighQuality);
		if(!contour){preview.Source=showFilter?filtered:original;return;}
		var source=filtered;
		var area=(Grid)preview.Parent;
		var host=PresentationSource.FromVisual(preview);
		double dpi=host==null?1:host.CompositionTarget.TransformToDevice.M11;
		double scale=dpi*Math.Min(area.ActualWidth/source.Width,area.ActualHeight/source.Height);
		int w=Math.Max(1,(int)(source.Width*scale)),h=Math.Max(1,(int)(source.Height*scale));
		if(scale<=0 || (w>=source.PixelWidth && h>=source.PixelHeight)){preview.Source=source;return;}
		w=Math.Min(w,source.PixelWidth);
		h=Math.Min(h,source.PixelHeight);
		if(contourPreview!=null && contourPreview.PixelWidth==w && contourPreview.PixelHeight==h){
			preview.Source=contourPreview;
			return;
		}
		preview.Source=contourPreview??source;
		var job=resizing=new CancellationTokenSource();
		var token=job.Token;
		try{
			if(contourPreview!=null)await Task.Delay(80,token);
			var small=await Task.Run(()=>ReduceContour(source,w,h,token),token);
			if(token.IsCancellationRequested)return;
			contourSource=source;
			preview.Source=contourPreview=small;
		}catch(OperationCanceledException){}
		finally{if(resizing==job)resizing=null;job.Dispose();}
	}
	async void Update(){
		int n=Step(levels);
		bool gray=bw.IsChecked==true;
		bool contour=contourBox.IsChecked==true;
		var newMarks=numbers.IsChecked==true?new List<Filter.NumberMark>():null;
		double s=simple.Value,f=detail.Value;
		Find<TextBlock>("N").Text=n.ToString();Find<TextBlock>("S").Text=s.ToString("0.##");Find<TextBlock>("F").Text=f.ToString("0.##");
		if(original==null || importing || loading)return;
		if(pending!=null)pending.Cancel();
		var job=pending=new CancellationTokenSource();
		var token=job.Token;
		var src=original;
		save.IsEnabled=false;status.Text="Applying filter…";
		try{
			// Vent kort på flere bevægelser af skyderen. En ny ændring annullerer den ventende beregning.
			await Task.Delay(130,token);
			var colors=new List<int>();
			// Genbrug farvetildelingen ved manuelle farvevalg, så kantjusteringer bevarer paletten.
			var state=customColors?paletteState:new Filter.PaletteState();
			BitmapSource result;
			await imageWork.WaitAsync(token);
			try{
				result=await Task.Run(()=>Filter.Apply(src,n,s,f,token,colors,state,gray,contour,newMarks),token);
			}finally{imageWork.Release();}
			if(token.IsCancellationRequested)return;
			paletteState=state;
			marks=newMarks;
			SetColors(colors);
			filteredIsContour=contour;
			filtered=result;Show();save.IsEnabled=true;
			status.Text=Path.GetFileName(file)+"     "+src.PixelWidth+" × "+src.PixelHeight+" px";
		}catch(Exception ex){
			if(!token.IsCancellationRequested){
				filtered=null;
				SetColors(new List<int>());
				Show();
				Error("Could not apply the filter",ex);
			}
		}
		finally{if(pending==job)pending=null;job.Dispose();}
	}
	static void Encode(BitmapSource image,Stream output){
		var png=new PngBitmapEncoder();
		png.Frames.Add(BitmapFrame.Create(image));png.Save(output);
	}
	// Skriv i målmappen, så en færdig fil kan erstatte den gamle på samme drev. Ved skrivefejl bevares den gamle fil.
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
		var dialog=new SaveFileDialog{Title="Save as PNG",Filter="PNG image|*.png",FileName=Path.GetFileNameWithoutExtension(file)+"-cutout.png",DefaultExt=".png"};
		if(dialog.ShowDialog(win)!=true)return;
		try{
			if(String.Equals(Path.GetFullPath(file),dialog.FileName,StringComparison.OrdinalIgnoreCase)
				|| !String.Equals(Path.GetExtension(dialog.FileName),".png",StringComparison.OrdinalIgnoreCase)){
				Error("Could not save the image",new InvalidOperationException("Choose a different file name ending in .png to keep the original image."));return;
			}
			WriteSafely(dialog.FileName,output=>Encode(ExportImage(),output));
			status.Text="Saved as "+dialog.FileName;
		}catch(Exception ex){Error("Could not save the image",ex);}
	}
	// Bevar de faste talværdier, så scripts kan genkende resultatet af --test. Kode 1 er reserveret til uventede fejl.
	enum TestExitCode {
		Success = 0,
		PngDimensionsChanged = 2,
		PngAlphaChanged = 3,
		InvalidPaletteSize = 4,
		ControlsTooNarrow = 5,
		InvalidJpegFilterResult = 6,
		InvalidDialogSettings = 7,
		SliderPositionMismatch = 8,
		EdgeLabelMismatch = 9,
		InsufficientEdgeEffect = 10,
		InvalidSwatchDescription = 11,
		PalettePixelMismatch = 12,
		CopiedHexMismatch = 13,
		LastCopiedColorMismatch = 14,
		InvalidPaletteJson = 15,
		EdgeChangeResetCustomColors = 16,
		LevelChangeKeptCustomColors = 17,
		ColorReplacementMismatch = 18,
		PixelLimitExceededWithoutError = 19,
		ExtremeDimensionsAccepted = 20,
		InvalidImageAccepted = 21,
		MissingFormatErrorMessage = 22,
		WriteErrorSuppressed = 23,
		OriginalFileChangedOnFailure = 24,
		FileReplacementFailed = 25,
		PaletteExpansionMismatch = 26,
		GrayControlMismatch = 27,
		GrayPaletteMismatch = 28,
		ContourMismatch = 29,
		BrokenContourPreview = 30,
		RandomPaletteMismatch = 31,
		NumberMismatch = 32,
	}

	TestExitCode Test(){
		CheckSize(8000,8000);
		try{CheckSize(8001,8000);return TestExitCode.PixelLimitExceededWithoutError;}catch(InvalidDataException){}
		try{CheckSize(int.MaxValue,int.MaxValue);return TestExitCode.ExtremeDimensionsAccepted;}catch(InvalidDataException){}
		try{Decode(new MemoryStream(new byte[]{1,2,3}));return TestExitCode.InvalidImageAccepted;}
		catch(Exception ex){if(!Explain(ex).Contains("format"))return TestExitCode.MissingFormatErrorMessage;}
		string target=Path.GetTempFileName();
		try{
			File.WriteAllText(target,"original");
			try{
				WriteSafely(target,stream=>{stream.WriteByte(0);throw new IOException();});
				return TestExitCode.WriteErrorSuppressed;
			}catch(IOException){}
			if(File.ReadAllText(target)!="original")return TestExitCode.OriginalFileChangedOnFailure;
			WriteSafely(target,stream=>stream.WriteByte(42));
			if(File.ReadAllBytes(target)[0]!=42)return TestExitCode.FileReplacementFailed;
		}finally{File.Delete(target);}
		var json=PaletteJson(new List<int>{0xff0000,0x0000fe});
		var rows=new JavaScriptSerializer().Deserialize<Dictionary<string,object>[]>(json);
		if(rows.Length!=2 || (int)rows[0]["number"]!=1 || (int)rows[1]["number"]!=2
			|| (string)rows[0]["hex"]!="#FF0000" || !(bool)rows[0]["exactMatch"]
			|| (string)rows[1]["cssName"]!="Blue" || (bool)rows[1]["exactMatch"]
			|| (int)((Dictionary<string,object>)rows[1]["rgb"])["b"]!=254)return TestExitCode.InvalidPaletteJson;
		if(new Swatch(0xff0000).Label!="Red" || new Swatch(0xfe0000).Label!="≈ Red" ||
			new Swatch(0x0000ff).Hex!="#0000FF")return TestExitCode.InvalidSwatchDescription;
		SetColors(new List<int>{0xff0000,0x0000ff});
		var expander=Find<Expander>("PaletteExpander");
		if(expander.IsExpanded)return TestExitCode.PaletteExpansionMismatch;
		var setup=new App(true);
		setup.bw.IsChecked=true;
		setup.contourBox.IsChecked=true;
		setup.numbers.IsChecked=true;
		setup.Find<Expander>("PaletteExpander").IsExpanded=true;
		setup.levels.Value=20;setup.simple.Value=2.35;setup.detail.Value=2.75;
		CopySettings(setup);
		if(contourBox.IsChecked!=true)return TestExitCode.ContourMismatch;
		if(numbers.IsChecked!=true)return TestExitCode.NumberMismatch;
		numbers.IsChecked=false;
		contourBox.IsChecked=false;
		Slider tone;
		var grayDialog=GrayDialog(128,out tone);
		grayDialog.Measure(new Size(360,400));
		if(bw.IsChecked!=true || tone.Minimum!=0 || tone.Maximum!=255 || tone.Value!=128)return TestExitCode.GrayControlMismatch;
		tone.Value=255;
		grayDialog.Close();
		bw.IsChecked=false;
		SetColors(new List<int>{0xff0000,0x0000ff});
		if(!expander.IsExpanded)return TestExitCode.PaletteExpansionMismatch;
		if(Find<TextBlock>("S").Text!=(2.35).ToString() || Find<TextBlock>("F").Text!=(2.75).ToString())return TestExitCode.EdgeLabelMismatch;
		if(levels.Value!=20 || simple.Value!=2.35 || detail.Value!=2.75 ||
			!setup.save.IsDefault || setup.save.IsEnabled || !setup.Find<Button>("Cancel").IsCancel)return TestExitCode.InvalidDialogSettings;
		((FrameworkElement)win.Content).Measure(new Size(1080,730));
		((FrameworkElement)win.Content).Arrange(new Rect(0,0,1080,730));
		if(Find<Button>("Choose").ActualWidth<50 || levels.ActualWidth<100)return TestExitCode.ControlsTooNarrow;
		string copied=null;
		copyText=value=>copied=value;
		var palette=Find<ItemsControl>("Palette");
		foreach(var item in palette.Items){
			var row=palette.ItemContainerGenerator.ContainerFromItem(item);
			var panel=(DockPanel)VisualTreeHelper.GetChild(row,0);
			var button=(Button)panel.Children[1];
			button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
			if(copied!=((Swatch)item).Hex)return TestExitCode.CopiedHexMismatch;
		}
		if(copied!="#0000FF")return TestExitCode.LastCopiedColorMismatch;
		customColors=true;
		simple.Value=6;detail.Value=2;
		if(!customColors)return TestExitCode.EdgeChangeResetCustomColors;
		levels.Value=4;
		if(customColors)return TestExitCode.LevelChangeKeptCustomColors;
		var twoTone=new int[400*100];
		for(int i=0;i<twoTone.Length;i++)twoTone[i]=i%400<200?0x7fff0000:unchecked((int)0xff0000ff);
		var testImage=BitmapSource.Create(400,100,96,96,PixelFormats.Bgra32,null,twoTone,1600);
		testImage.Freeze();
		var state=new Filter.PaletteState();
		var grays=new List<int>();
		Filter.Apply(testImage,2,0,3,CancellationToken.None,grays,state,true).CopyPixels(twoTone,1600,0);
		if(twoTone[10]!=0x7f4c4c4c || twoTone[390]!=unchecked((int)0xff1d1d1d)
			|| !grays.Contains(0x4c4c4c) || !grays.Contains(0x1d1d1d))return TestExitCode.GrayPaletteMismatch;
		state=state.Replace(0xff0000,0x123456);
		state=state.Replace(0x2e2e2e,0xffffff,true);
		var rng=new Random(42);
		var randomButton=Find<Button>("Randomize");
		paletteState=state;
		save.IsEnabled=true;
		if(!randomButton.IsEnabled)return TestExitCode.RandomPaletteMismatch;
		randomButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,randomButton));
		if(!customColors || paletteState==state)return TestExitCode.RandomPaletteMismatch;
		contourBox.IsChecked=true;
		if(randomButton.IsEnabled)return TestExitCode.RandomPaletteMismatch;
		contourBox.IsChecked=false;
		save.IsEnabled=false;
		foreach(bool gray in new[]{false,true}){
			var shuffled=state.Randomize(rng,gray);
			var values=shuffled.PaletteFor(gray);
			if(shuffled.Map!=state.Map || values[0]==values[1])return TestExitCode.RandomPaletteMismatch;
			foreach(int value in values){
				if(Array.IndexOf(state.PaletteFor(gray),value)>=0 || (gray && value!=(value&255)*0x010101))
					return TestExitCode.RandomPaletteMismatch;
			}
			if(gray && shuffled.Colors!=state.Colors)return TestExitCode.RandomPaletteMismatch;
		}
		grays.Clear();
		Filter.Apply(testImage,2,5,2,CancellationToken.None,grays,state,true).CopyPixels(twoTone,1600,0);
		if(twoTone[10]!=0x7fffffff || !grays.Contains(0xffffff) || grays.Contains(0x123456))return TestExitCode.GrayPaletteMismatch;
		var ink=new List<int>();
		Filter.Apply(testImage,2,0,3,CancellationToken.None,ink,state,true,true).CopyPixels(twoTone,1600,0);
		if(ink.Count!=2 || ink[0]!=0 || ink[1]!=0xffffff)return TestExitCode.ContourMismatch;
		for(int i=0;i<twoTone.Length;i++)
			if(twoTone[i]!=(Math.Abs(i%400-199)<=1?-1:unchecked((int)0xff000000)))return TestExitCode.ContourMismatch;
		marks=new List<Filter.NumberMark>();
		Filter.FindNumbers(new[]{-1,0,-1},3,new List<int>{0xffffff},marks,CancellationToken.None);
		if(marks.Count!=2 || marks[0].Number!=1 || marks[1].Number!=1 || marks[1].X!=2)return TestExitCode.NumberMismatch;
		foreach(bool contour in new[]{false,true}){
			marks.Clear();
			var colors=new List<int>();
			filtered=Filter.Apply(testImage,2,0,3,CancellationToken.None,colors,state,false,contour,marks);
			SetColors(colors);
			if(marks.Count!=2 || colors[marks[0].Number-1]!=0x123456 || colors[marks[1].Number-1]!=0xff
				|| !((Swatch)palette.Items[0]).Label.StartsWith("1  "))return TestExitCode.NumberMismatch;
			if(contour){
				var numbered=new int[twoTone.Length];
				ExportImage().CopyPixels(numbered,1600,0);
				if(numbered[0]!=twoTone[0] || Array.TrueForAll(numbered,p=>p==unchecked((int)0xff000000) || p==-1))
					return TestExitCode.NumberMismatch;
			}
		}
		filtered=null;
		marks=null;
		int[] bands={0,0x123456,-1,-1,-1,-1};
		var horizontal=BitmapSource.Create(2,3,96,96,PixelFormats.Bgra32,null,bands,8);
		Filter.Apply(horizontal,2,0,3,CancellationToken.None,contour:true).CopyPixels(bands,8,0);
		for(int i=0;i<bands.Length;i++)
			if(bands[i]!=(i<4?-1:unchecked((int)0xff000000)))return TestExitCode.ContourMismatch;
		// En skrå grænse skal stadig hænge sammen ved kraftig nedskalering.
		var diagonal=new int[401*401];
		for(int i=0;i<diagonal.Length;i++)diagonal[i]=i%401<i/401?-1:unchecked((int)0xff000000);
		var split=BitmapSource.Create(401,401,96,96,PixelFormats.Bgra32,null,diagonal,401*4);
		var outline=Filter.Apply(split,2,0,3,CancellationToken.None,contour:true);
		var reduced=ReduceContour(outline,37,37,CancellationToken.None);
		byte[] mask=new byte[37*37];
		reduced.CopyPixels(mask,37,0);
		for(int y=0;y<37;y++){
			if(mask[y*37+y]!=255 || (y>0 && mask[y*37+y-1]!=255))return TestExitCode.BrokenContourPreview;
			if(y>2 && mask[y*37]!=0)return TestExitCode.BrokenContourPreview;
		}
		foreach(int edge in new[]{0,5,10}){
			var actual=new List<int>();
			var edited=Filter.Apply(testImage,2,edge,3-edge/5,CancellationToken.None,actual,state);
			edited.CopyPixels(twoTone,1600,0);
			if(twoTone[10]!=0x7f123456 || twoTone[390]!=unchecked((int)0xff0000ff)
				|| !actual.Contains(0x123456) || actual.Contains(0xff0000))return TestExitCode.ColorReplacementMismatch;
		}
		for(int pass=0;pass<50;pass++){
			foreach(var slider in new[]{levels,simple,detail}){
				var track=(Track)slider.Template.FindName("PART_Track",slider);
				for(int i=0;i<=100;i++){
					double t=(pass%2==0?i:100-i)/100.0;
					SetPosition(slider,track.Thumb.ActualWidth/2+t*(track.ActualWidth-track.Thumb.ActualWidth));
					if(Math.Abs(slider.Value-(slider.Minimum+t*(slider.Maximum-slider.Minimum)))>.0001)return TestExitCode.SliderPositionMismatch;
				}
				if(slider==levels)levels.Value=Step(levels);
			}
		}
		if(Find<TextBlock>("F").Text!="1")return TestExitCode.EdgeLabelMismatch;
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
			if(!processed.IsFrozen || processed.PixelWidth!=w)return TestExitCode.InvalidJpegFilterResult;
			var middle=new int[data.Length];
			processed.CopyPixels(middle,w*4,0);
			foreach(var settings in new[]{new[]{5.0,1},new[]{5.0,1.8},new[]{5.0,2.2},new[]{5.0,3},new[]{4.8,2},new[]{5.2,2}}){
				var other=new int[data.Length];
				Filter.Apply(photo,5,settings[0],settings[1],CancellationToken.None).CopyPixels(other,w*4,0);
				int changed=0;
				for(int i=0;i<other.Length;i++)if(other[i]!=middle[i])changed++;
				if(changed<100)return TestExitCode.InsufficientEdgeEffect;
			}
		}
		foreach(int s in new[]{0,5,10}){
			int n=s==0?2:s==5?5:20;
			var used=new List<int>();
			var result=Filter.Apply(src,n,s,3-s/5,CancellationToken.None,used);
			using(var stream=new MemoryStream()){
				Encode(result,stream);stream.Position=0;
				var read=Decode(stream);
				if(read.PixelWidth!=w || read.PixelHeight!=h)return TestExitCode.PngDimensionsChanged;
				var px=new int[data.Length];read.CopyPixels(px,w*4,0);
				var colors=new System.Collections.Generic.HashSet<int>();
				for(int i=0;i<px.Length;i++){
					if((px[i]>>24)!=(data[i]>>24))return TestExitCode.PngAlphaChanged;
					if((px[i]>>24)!=0)colors.Add(px[i]&0xffffff);
				}
				if(colors.Count>n || colors.Count<2)return TestExitCode.InvalidPaletteSize;
				if(used.Count!=colors.Count || !colors.SetEquals(used))return TestExitCode.PalettePixelMismatch;
			}
		}
		return TestExitCode.Success;
	}
}



