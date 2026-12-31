using System;

partial class Probe {
    // Round 13, A at 0.62. Central even/odd columns, excluding the two rows
    // nearest each end of each ramp. Only used by --check, never for rendering.
    void CheckCorrections() {
        byte[] even={
            1,1,2,2,3,3,3,4,15,16,16,17,17,17,18,18,19,19,19,20,20,21,21,22,22,22,23,23,24,24,25,36,36,37,37,38,38,39,39,39,40,40,41,41,41,42,42,43,43,44,44,44,45,45,46,57,58,58,58,59,
            61,61,62,62,63,63,63,64,64,65,76,77,77,77,78,78,79,79,80,80,80,81,81,82,82,82,83,83,84,84,85,85,85,97,97,98,98,99,99,99,100,100,101,101,102,102,102,103,103,104,104,105,105,105,106,106,118,118,118,119,
            121,121,122,122,123,123,124,124,124,125,125,126,137,138,138,138,139,139,140,140,140,141,141,142,142,143,143,143,144,144,145,145,146,146,146,158,158,159,159,159,160,160,161,161,162,162,162,163,163,164,164,165,165,165,166,166,167,167,179,179,
            181,182,182,182,183,183,184,184,185,185,185,186,186,187,187,187,188,199,200,200,201,201,201,202,202,203,203,204,204,204,205,205,206,206,206,207,218,219,219,220,220,221,221,221,222,222,223,223,223,224,224,225,225,225,226,226,227,227,228,228
        };
        byte[] odd={
            3,3,3,6,6,9,9,9,12,12,12,12,15,15,15,18,18,20,20,21,23,23,23,23,26,26,26,29,29,32,32,35,35,35,35,38,38,38,41,41,44,44,44,47,47,47,47,50,50,50,53,53,56,56,56,59,59,59,61,61,
            67,67,70,70,70,70,73,73,73,73,76,76,79,79,82,82,82,82,85,85,85,88,88,91,91,94,94,94,94,97,97,97,97,100,100,102,102,105,105,105,105,108,108,108,108,111,111,114,114,117,117,117,120,120,120,120,123,123,126,126,
            132,132,132,132,135,135,138,138,140,140,140,141,143,143,143,146,146,146,149,149,152,152,152,155,155,155,155,158,158,161,161,164,164,164,164,167,167,167,167,170,170,173,173,176,176,176,179,179,179,179,182,182,182,184,184,187,187,187,190,190,
            193,196,196,199,199,199,202,202,202,205,205,205,208,208,211,211,211,214,214,214,214,217,217,217,220,220,223,223,223,225,225,225,225,228,228,231,231,234,234,234,237,237,237,237,240,240,240,243,243,246,246,246,249,249,249,249,252,252,252,255
        };
        if(even.Length!=240 || odd.Length!=240 || tuningCases.Length!=6)
            throw new Exception("Incomplete calibration data");
        foreach(var t in tuningCases) {
            if(t.Sigma!=.62f || t.Weight!=66) throw new Exception("Sampling changed");
            foreach(int sign in new[]{-1,1}) {
                var before=new Coefficients(sign,t.Sigma,t.Weight/255f);
                var after=new Coefficients(sign,t.Sigma,t.Weight/255f);
                after.Correct(t.Even,t.Odd);
                for(int p=0;p<4;p++) for(int d=-2;d<=2;d++) {
                    double expected=d==0?((p%2==0?t.Even:t.Odd)/255.0):0;
                    if(Math.Abs(after.Sample(p,d)-before.Sample(p,d)-expected)>1e-6)
                        throw new Exception("Correction changed sampling");
                }
            }
            double gap=0,brightness=0;
            for(int i=0;i<even.Length;i++) {
                int level=i+2+4*(i/60);
                double a=Replay(even[i],level,t.Even), b=Replay(odd[i],level,t.Odd);
                gap+=Math.Abs(a-b);
                brightness+=Math.Abs((a+b)*.5-level);
            }
            // Measured main lobes of the two isolated white lines, both directions.
            double x=128.0/(128+108+t.Even), y=132.0/(132+129+t.Odd);
            Log("R13 replay "+t.Label+" gap="+(gap/even.Length).ToString("F3")+
                " brightnessMAE="+(brightness/even.Length).ToString("F3")+
                " shift="+x.ToString("F3")+"/"+y.ToString("F3"));
            if(t.Even!=0 && (gap/even.Length>3.1 || Math.Abs(x-.5)>.02 || Math.Abs(y-.5)>.02))
                throw new Exception("Replay outside expected range");
        }
        Log("PASS 48 phase corrections, 240-level replay estimates only, no R14 display readback");
    }
    static double Replay(int value,int level,int adjustment) {
        return Math.Max(0,Math.Min(255,value+Math.Round(level*adjustment/255.0)));
    }
}
