using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
class MakeIcon {
    static byte[] Make(int size) {
        using(var m=new MemoryStream())
        using(var bmp=new Bitmap(size,size,PixelFormat.Format32bppArgb)) {
            using(var g=Graphics.FromImage(bmp)) {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.ScaleTransform(size/64f,size/64f);
                using(var path=new GraphicsPath()) {
                    for(int i=0;i<4;i++)path.AddArc(i==0||i==3?0:34,i<2?0:34,30,30,180+i*90,90);
                    path.CloseFigure();
                    using(var bg=new SolidBrush(Color.FromArgb(13,60,62)))g.FillPath(bg,path);
                }
                using(var stroke=new Pen(Color.FromArgb(82,237,195),5)) {
                    stroke.StartCap=stroke.EndCap=LineCap.Round;
                    g.DrawArc(stroke,11,11,42,42,0,273);
                }
                g.FillPolygon(Brushes.White,new[]{new PointF(19,30),new PointF(53,13),new PointF(37,47),new PointF(32,35)});
            }
            bmp.Save(m,ImageFormat.Png);return m.ToArray();
        }
    }
    static void Main(string[] args) {
        int[] sizes={16,20,24,32,40,48,64,128,256};
        using(var file=File.Create(args[0]))
        using(var w=new BinaryWriter(file)) {
            w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            byte[][] images=new byte[sizes.Length][];
            for(int i=0;i<sizes.Length;i++) {
                int n=sizes[i];images[i]=Make(n);
                w.Write((byte)n);w.Write((byte)n);w.Write((short)0);
                w.Write((short)1);w.Write((short)32);w.Write(images[i].Length);w.Write(offset);offset+=images[i].Length;
            }
            foreach(byte[] img in images)w.Write(img);
        }
    }
}
