using System;
using System.Threading;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static class Filter {
	// Map knytter hver RGB-gruppe til et indeks i Colors. Et farveskift ændrer kun Colors, så områderne bevarer deres form.
	public sealed class PaletteState {
		internal byte[] Map;
		internal int[] Colors;
		int[] grayColors;
		static int Gray(int rgb){
			int value=(299*(rgb>>16)+587*((rgb>>8)&255)+114*(rgb&255)+500)/1000;
			return value*0x010101;
		}
		public int[] PaletteFor(bool bw){
			return bw?(grayColors??Array.ConvertAll(Colors,Gray)):Colors;
		}
		public PaletteState Randomize(Random random,bool bw){
			var current=PaletteFor(bw);
			var taken=new HashSet<int>(current);
			var replacements=new Dictionary<int,int>();
			// Felter med samme farve skal stadig høre sammen efter farveskiftet.
			foreach(int color in current){
				if(replacements.ContainsKey(color))continue;
				int next;
				do{
					next=bw?random.Next(256)*0x010101:random.Next(0x1000000);
				}while(!taken.Add(next));
				replacements[color]=next;
			}
			var values=Array.ConvertAll(current,c=>replacements[c]);
			return new PaletteState{Map=Map,Colors=bw?Colors:values,grayColors=bw?values:null};
		}
		public PaletteState Replace(int from,int to,bool bw=false){
			// Begge paletter deler de samme områder. En gråtoneændring bevarer RGB-farverne.
			var next=new PaletteState{Map=Map,Colors=(int[])Colors.Clone(),grayColors=(int[])PaletteFor(true).Clone()};
			var current=bw?next.grayColors:next.Colors;
			for(int i=0;i<current.Length;i++){
				if(current[i]!=from)continue;
				if(!bw)next.Colors[i]=to;
				next.grayColors[i]=Gray(to);
			}
			return next;
		}
	}
	// Hver gruppe opsamler vægtede farvesummer. Normalisering giver gruppens gennemsnitlige RGB-farve.
	struct Bin {
		public double r,g,b,n;
		public void Add(double red,double green,double blue,double weight) {
			r+=red*weight; g+=green*weight; b+=blue*weight; n+=weight;
		}
		public void Normalize() { if(n>0){r/=n; g/=n; b/=n;} }
		public double Distance(Bin p) {
			double x=r-p.r,y=g-p.g,z=b-p.b;
			return 3*x*x+4*y*y+2*z*z;
		}
		public int Pixel() {return ((int)Math.Round(r)<<16)|((int)Math.Round(g)<<8)|(int)Math.Round(b);}
	}
	// De fem øverste bit fra hver kanal giver 32 × 32 × 32 mulige grupper i histogrammet.
	static int Key(int p) {return ((p>>9)&31744)|((p>>6)&992)|((p>>3)&31);}
	static int[] Palette(int[] pixels,int count,out byte[] map) {
		var hist=new Bin[32768];
		// Vægt med alfakanalen, så helt gennemsigtige pixels ikke påvirker paletten.
		foreach(int p in pixels) hist[Key(p)].Add((p>>16)&255,(p>>8)&255,p&255,(uint)p>>24);
		var colors=new Bin[count];
		map=new byte[hist.Length];
		for(int i=0;i<hist.Length;i++){
			hist[i].Normalize();
			if(hist[i].n>colors[0].n) colors[0]=hist[i];
		}
		// Start med den hyppigste gruppe. Vælg derefter grupper, der både er udbredte og ligger langt fra de valgte farver.
		var distances=new double[hist.Length];
		for(int k=1;k<count;k++){
			double best=-1;
			for(int i=0;i<hist.Length;i++){
				if(hist[i].n==0)continue;
				double d=hist[i].Distance(colors[k-1]);
				distances[i]=k==1?d:Math.Min(d,distances[i]);
				double score=distances[i]*Math.Sqrt(hist[i].n);
				if(score>best){best=score; colors[k]=hist[i];}
			}
		}
		// Fordel grupperne på nærmeste farve og beregn nye gennemsnit, indtil fordelingen er stabil eller 14 runder er kørt.
		for(int pass=0;pass<14;pass++){
			var sums=new Bin[count];
			bool changed=false;
			for(int i=0;i<hist.Length;i++){
				Bin c=hist[i];
				if(c.n==0)continue;
				int pick=0;
				double min=double.MaxValue;
				for(int k=0;k<count;k++){
					double d=c.Distance(colors[k]);
					if(d<min){pick=k;min=d;}
				}
				if(map[i]!=pick)changed=true;
				map[i]=(byte)pick;
				sums[pick].Add(c.r,c.g,c.b,c.n);
			}
			for(int k=0;k<count;k++) if(sums[k].n>0){sums[k].Normalize();colors[k]=sums[k];}
			if(!changed && pass>0)break;
		}
		// Nye kantindstillinger kan give RGB-grupper, der manglede i den første prøve. Tildel også dem en farve.
		for(int i=0;i<hist.Length;i++){
			if(hist[i].n!=0)continue;
			var center=new Bin{r=(i>>10)*8+3.5,g=((i>>5)&31)*8+3.5,b=(i&31)*8+3.5};
			double best=double.MaxValue;
			for(byte k=0;k<count;k++){
				double distance=center.Distance(colors[k]);
				if(distance<best){best=distance;map[i]=k;}
			}
		}
		return Array.ConvertAll(colors,c=>c.Pixel());
	}

	// Fjern små farveøer med flertalsafstemning i et vindue omkring hver pixel. Ved stemmelighed har midterfarven forrang.
	static void Slide(byte[] a,int w,int h,int x,int y,int radius,int[] votes){
		int top=Math.Max(0,y-radius)*w,bottom=Math.Min(h-1,y+radius)*w;
		int left=x-radius-1,right=x+radius;
		for(int row=top;row<=bottom;row+=w){
			if(left>=0)votes[a[row+left]]--;
			if(right>=0 && right<w)votes[a[row+right]]++;
		}
	}
	static byte[] Smooth(byte[] a,int w,int h,double radius,double strength,int count,CancellationToken token){
		var b=new byte[a.Length];
		int inner=(int)radius,outer=(int)Math.Ceiling(radius);
		int[] votes=new int[count+1],wide=new int[count+1];
		// Vægt den yderste ring gradvist, og giv midterfarven ekstra vægt ved en delvis gennemgang.
		double fraction=radius-inner;
		double area=(1-fraction)*Math.Pow(2*inner+1,2)+fraction*Math.Pow(2*outer+1,2);
		double bias=(1-strength)*area;
		for(int y=0;y<h;y++){
			token.ThrowIfCancellationRequested();
			Array.Clear(votes,0,votes.Length);
			Array.Clear(wide,0,wide.Length);
			for(int x=-outer;x<w;x++){
				Slide(a,w,h,x,y,inner,votes);
				if(outer!=inner)Slide(a,w,h,x,y,outer,wide);
				if(x<0)continue;
				int i=y*w+x;
				byte best=a[i];
				if(best==count) {b[i]=best;continue;}
				double high=votes[best]+fraction*(wide[best]-votes[best])+bias;
				for(byte j=0;j<count;j++){
					double score=votes[j]+fraction*(wide[j]-votes[j]);
					if(score>high){high=score;best=j;}
				}
				b[i]=best;
			}
		}
		return b;
	}

	static int Field(int pixel){
		return (pixel>>24)==0?-1:pixel&0xffffff;
	}
	static int DrawContours(int[] pixels,int width,CancellationToken token){
		const int White=unchecked((int)0xffffffff),Black=unchecked((int)0xff000000);
		// Sammenlign kun med højre og nederste nabo, så hver grænse tegnes én gang.
		// Begge naboer har stadig deres oprindelige farve, når vi overskriver feltet.
		for(int row=0;row<pixels.Length;row+=width){
			token.ThrowIfCancellationRequested();
			for(int i=row;i<row+width;i++){
				int color=Field(pixels[i]);
				bool edge=(i+1<row+width && color!=Field(pixels[i+1]))
					|| (i+width<pixels.Length && color!=Field(pixels[i+width]));
				pixels[i]=edge?White:Black;
			}
		}
		// Udvid én pixel på hver side. Gem kun den oprindelige kant, så stregen ikke vokser videre.
		var above=new bool[width];
		int white=0;
		for(int row=0;row<pixels.Length;row+=width){
			token.ThrowIfCancellationRequested();
			bool left=false;
			for(int x=0;x<width;x++){
				int i=row+x;
				bool center=pixels[i]==White;
				if(center || left || above[x] || (x+1<width && pixels[i+1]==White)
					|| (i+width<pixels.Length && pixels[i+width]==White)){
					pixels[i]=White;
					white++;
				}
				left=above[x]=center;
			}
		}
		return white;
	}
	public struct NumberMark {
		public int X,Y,Number;
	}
	// Afstand til nærmeste kant i feltet. Den høje bit markerer besøgte pixels.
	internal static void FindNumbers(int[] pixels,int w,List<int> colors,List<NumberMark> marks,CancellationToken token){
		int length=pixels.Length;
		var depth=new ushort[length];
		for(int i=0;i<length;i++){
			if(i%w==0)token.ThrowIfCancellationRequested();
			int c=Field(pixels[i]);
			if(c<0)continue;
			int left=i%w==0 || Field(pixels[i-1])!=c?0:depth[i-1];
			int up=i<w || Field(pixels[i-w])!=c?0:depth[i-w];
			depth[i]=(ushort)(1+Math.Min(left,up));
		}
		for(int i=length-1;i>=0;i--){
			if(i%w==0)token.ThrowIfCancellationRequested();
			int c=Field(pixels[i]);
			if(c<0)continue;
			int right=i%w==w-1 || Field(pixels[i+1])!=c?0:depth[i+1];
			int down=i+w>=length || Field(pixels[i+w])!=c?0:depth[i+w];
			depth[i]=(ushort)Math.Min(depth[i],1+Math.Min(right,down));
		}
		var queue=new Queue<int>();
		var centers=new List<int>();
		for(int start=0;start<length;start++){
			if((start&65535)==0)token.ThrowIfCancellationRequested();
			if(depth[start]==0 || depth[start]>=32768)continue;
			int color=Field(pixels[start]),best=0,count=0;
			queue.Enqueue(start);
			depth[start]|=32768;
			centers.Clear();
			while(queue.Count>0){
				if((++count&65535)==0)token.ThrowIfCancellationRequested();
				int i=queue.Dequeue(),d=depth[i]&32767;
				if(d>best){best=d;centers.Clear();}
				if(d==best)centers.Add(i);
				if(i%w>0)Visit(i-1,color,pixels,depth,queue);
				if(i%w<w-1)Visit(i+1,color,pixels,depth,queue);
				if(i>=w)Visit(i-w,color,pixels,depth,queue);
				if(i+w<length)Visit(i+w,color,pixels,depth,queue);
			}
			int center=centers[centers.Count/2];
			marks.Add(new NumberMark{X=center%w,Y=center/w,Number=colors.IndexOf(color)+1});
		}
	}
	static void Visit(int i,int color,int[] pixels,ushort[] depth,Queue<int> queue){
		if(depth[i]>=32768 || Field(pixels[i])!=color)return;
		depth[i]|=32768;
		queue.Enqueue(i);
	}
	public static BitmapSource Apply(BitmapSource source,int levels,double simplicity,double fidelity,CancellationToken token,
		System.Collections.Generic.List<int> used=null,PaletteState state=null,bool bw=false,bool contour=false,List<NumberMark> marks=null){
		int width=source.PixelWidth,height=source.PixelHeight;
		double longest=Math.Max(width,height);
		// Større kantforenkling reducerer arbejdsbilledets opløsning. Resultatet tegnes stadig i originalens størrelse.
		double spacing=1+.12*simplicity*simplicity;
		double target=Math.Max(96,Math.Min(1900+500*fidelity,longest*3)/spacing);
		double scale=Math.Min(1.0,target/longest);
		int w=Math.Max(1,(int)Math.Round(width*scale)),h=Math.Max(1,(int)Math.Round(height*scale));
		BitmapSource sample=source;
		if(w!=width || h!=height){
			sample=new TransformedBitmap(source,new ScaleTransform((double)w/width,(double)h/height));
			w=sample.PixelWidth; h=sample.PixelHeight;
		}
		if(sample.Format!=PixelFormats.Bgra32)sample=new FormatConvertedBitmap(sample,PixelFormats.Bgra32,null,0);
		int[] px=new int[w*h];
		sample.CopyPixels(px,w*4,0);
		if(state==null)state=new PaletteState();
		if(state.Colors==null)state.Colors=Palette(px,levels,out state.Map);
		byte[] map=state.Map;
		int[] palette=state.PaletteFor(bw);
		// Indekset levels er reserveret til gennemsigtige pixels og ligger lige efter sidste paletfarve.
		byte[] labels=new byte[px.Length];
		for(int i=0;i<px.Length;i++) labels[i]=((uint)px[i]>>24)==0?(byte)levels:map[Key(px[i])];
		token.ThrowIfCancellationRequested();
		double amount=simplicity+3-fidelity;
		double radius=Math.Min(1,amount)+amount/3;
		double passes=1+simplicity/5+(3-fidelity);
		for(int i=0;radius>0 && i<passes;i++)
			labels=Smooth(labels,w,h,radius,Math.Min(1,passes-i),levels,token);
		int[] result=new int[checked(width*height)];
		source.CopyPixels(result,width*4,0);
		// Fordel vægten mellem nabopixels og vælg den stærkeste farve. Det giver skrå kanter uden nye blandingsfarver.
		double[] weights=new double[levels+1];
		int[] counts=new int[levels];
		for(int y=0;y<height;y++){
			token.ThrowIfCancellationRequested();
			double sy=Math.Max(0,(y+.5)*h/height-.5);
			int row=(int)sy*w,next=Math.Min(row+w,(h-1)*w);
			double dy=sy-(int)sy;
			for(int x=0;x<width;x++){
				int i=y*width+x;
				int alpha=result[i]&unchecked((int)0xff000000);
				if(alpha==0)continue;
				double sx=Math.Max(0,(x+.5)*w/width-.5);
				int l=(int)sx,r=Math.Min(w-1,l+1);
				double dx=sx-l;
				int a=labels[row+l],b=labels[row+r],c=labels[next+l],d=labels[next+r];
				int best=a;
				if(a!=b || a!=c || a!=d){
					weights[a]=(1-dx)*(1-dy); weights[b]+=dx*(1-dy);
					weights[c]+=(1-dx)*dy; weights[d]+=dx*dy;
					weights[levels]=0;
					if(weights[b]>weights[best])best=b;
					if(weights[c]>weights[best])best=c;
					if(weights[d]>weights[best])best=d;
					weights[a]=weights[b]=weights[c]=weights[d]=0;
				}
				if(best==levels)best=0;
				counts[best]++;
				result[i]=alpha|palette[best];
			}
		}
		if(contour && marks==null){
			int white=DrawContours(result,width,token);
			if(used!=null){
				if(white<result.Length)used.Add(0);
				if(white>0)used.Insert(white>result.Length-white?0:1,0xffffff);
			}
		}else if(used!=null || marks!=null){
			if(used==null)used=new List<int>();
			// Sortér en kopi efter antal pixels. Den oprindelige rækkefølge skal fortsat passe til Map.
			palette=(int[])palette.Clone();
			Array.Sort(counts,palette);
			for(int i=levels-1;i>=0 && counts[i]>0;i--)
				if(!used.Contains(palette[i]))used.Add(palette[i]);
			if(marks!=null){
				FindNumbers(result,width,used,marks,token);
				if(contour)DrawContours(result,width,token);
			}
		}
		var output=BitmapSource.Create(width,height,source.DpiX,source.DpiY,PixelFormats.Bgra32,null,result,width*4);
		output.Freeze();
		return output;
	}
}

