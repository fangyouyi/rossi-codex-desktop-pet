using System;
using System.Drawing;
using System.IO;

static partial class Bake
{
    // Cut at the dark glove side of the white bands. Every wrist retains
    // its original band, even when a different gesture is attached.
    static void GestureParts()
    {
        // Only the eyes enter the live poses. The fingers, collar and rounded
        // jaw come from the original head, even on a fully closed blink.
        using(var book=new Bitmap("Art/BookLid/source.png"))
            Cut(book,"readBlink",340,540,550,310,null);
        using(var lap=new Bitmap("Art/LapLid/source.png"))
            Cut(lap,"lapBlink",420,565,470,225,null);
        using (var sheet = new Bitmap("Art/Palm/source.png"))
        {
            if (sheet.Width != 1536 || sheet.Height != 1024)
                throw new InvalidDataException("Unexpected gesture art.");
            Cut(sheet,"palmRest",168,133,232,245,null);
            Cut(sheet,"palmWave",1090,136,295,247,null);
            Cut(sheet,"palmPinch",180,635,201,195,null);
            Cut(sheet,"palmGrip",660,623,213,206,null);
            Cut(sheet,"palmFlat",1150,592,220,240,null);
        }
        using (var sheet = new Bitmap("Art/rig/source.png"))
        {
            Cut(sheet,"armDown",195,426,146,205,PathOf(
                195,426,341,426,341,631,276,630,252,619,239,614,223,610,210,610,195,610));
            Cut(sheet,"armReach",679,430,170,180,PathOf(
                679,430,849,430,849,527,825,543,826,547,818,555,814,566,811,578,814,586,809,591,799,596,794,610,679,610));
        }
        using (var sheet = new Bitmap("Art/Work-Kit/source.png"))
        {
            Cut(sheet,"armWave",143,454,235,176,PathOf(
                143,454,275,454,314,474,318,482,326,492,341,500,352,504,365,504,377,510,377,630,143,630));
            Cut(sheet,"armUpper",601,417,174,191,PathOf(
                602,418,772,418,772,525,736,537,727,542,724,571,
                719,589,710,600,653,603,612,573,602,554));
            Cut(sheet,"armLower",658,525,140,81,PathOf(
                669,563,675,550,691,541,715,541,743,538,782,530,797,530,
                790,542,788,557,790,578,797,588,747,602,691,604,672,588));
        }
        // A paper grip uses the very same foreshortened fingers as the book.
        using (var book = new Bitmap("Art/Book/source.png"))
            Cut(book,"palmPaper",701,994,98,91,PathOf(
                708,1054,711,1041,714,1037,714,1031,719,1025,729,1022,
                746,1022,760,1027,764,1025,768,1010,772,995,783,996,796,1023,
                794,1042,776,1071,745,1074,732,1073,721,1069,714,1064,710,1059));
    }
}
