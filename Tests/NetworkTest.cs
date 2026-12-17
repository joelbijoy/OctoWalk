using System; using System.Linq; using System.Threading; using OctoWalk;
class Test {
 static int fails;
 static void Check(bool ok,string n){Console.WriteLine((ok?"PASS ":"FAIL ")+n); if(!ok)fails++;}
 static void Run(int ms,params Client[] c){for(int t=0;t<ms;t+=20){foreach(var x in c){x.Update();x.SendInput(x==mover?1:0,0);}Thread.Sleep(20);}}
 static Client mover;
 static PlayerState P(Client c,string n)=>c.World.Players.First(p=>p.Name==n);
 static int Main(){
  var s=new Server(); s.Start(7788);
  var a=new Client(); var b=new Client(); a.Join("127.0.0.1","Asha",7788); Run(300,a); b.Join("127.0.0.1","Ben",7788); Run(500,a,b);
  Check(a.Connected&&b.Connected&&a.World.Players.Count==2,"two clients join");
  float x=P(b,"Asha").X; mover=a; Run(1000,a,b); mover=null; Run(300,a,b);
  Check(P(b,"Asha").X>x+200,"movement syncs to the other client");
  Check(P(b,"Asha").Steps>5,"steps counted and synced");
  int st=P(a,"Ben").Steps; b.SendSimulatedSteps(); Run(300,a,b);
  Check(P(a,"Ben").Steps==st+10,"simulated steps sync");
  var d=new Client(); d.Join("127.0.0.1","asha",7788); Run(500,a,b,d);
  Check(!d.Active&&d.Error.Contains("already online"),"duplicate name rejected");
  int before=P(b,"Asha").Steps; a.Leave(); Run(500,b);
  Check(!P(b,"Asha").Online,"disconnect shown");
  a.Join("127.0.0.1","Asha",7788); Run(600,a,b);
  Check(P(b,"Asha").Online&&P(a,"Asha").Steps==before&&a.World.Players.Count==2,"rejoin restores progress");
  b.Watch(); Run(500,a,b); int seen=b.World.TeamSteps;
  a.SendSimulatedSteps(); Run(400,a,b);
  Check(!P(a,"Ben").Online&&b.World.TeamSteps==seen+10,"left player is offline and still gets live updates");
  b.Rejoin(); Run(500,a,b); Check(P(a,"Ben").Online,"rejoin from leaderboard");
  s.Stop(); Run(800,a,b); Check(!a.Connected,"host loss detected");
  s=new Server(); s.Start(7788); Run(4000,a,b); Check(a.Connected&&b.Connected,"auto reconnect after host restart");
  s.Stop(); return fails;
 }
}
