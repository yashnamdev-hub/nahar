using System;
using Sdcb.PaddleOCR;
class Program { static void Main() {
    var props = typeof(RotatedRect).GetProperties();
    foreach(var p in props) Console.WriteLine(p.Name);
    var fields = typeof(RotatedRect).GetFields();
    foreach(var f in fields) Console.WriteLine(f.Name);
} }
