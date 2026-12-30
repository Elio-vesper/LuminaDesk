import test from "node:test";
import assert from "node:assert/strict";
import { createFilmstripMotionClock, filmstripOffset } from "../src/desktop-filmstrip.mjs";
import { bootDesktopCanvas, desktopChangedPreviewIds, desktopLatestNavigation } from "../src/desktop-main.mjs";

test("both tracks keep phase over multiple live speed changes, including a paused edit", () => {
  const c = createFilmstripMotionClock();
  c.setRunning(0, true);
  const offset = (t,d) => filmstripOffset(600, d === "left" ? 78 : 84, c.distance(t), d, .3);
  for (const [time,rate] of [[1500,.3],[9500,2.5],[11500,1]]) {
    const before = ["left", "right"].map(d=>offset(time,d));
    c.setRate(time,rate);
    assert.deepEqual(["left","right"].map(d=>offset(time,d)),before);
  }
  assert.equal(c.distance(11500), 1500 + 8000*.3 + 2000*2.5);
  assert.equal(c.elapsed(11500),11500);
  c.setRunning(12000,false);
  const atPause=c.distance(12000);
  c.setRate(30000,2);
  assert.equal(c.distance(31000),atPause);
  c.setRunning(32000,true);
  assert.equal(c.distance(32500),atPause+1000);
});

test("move, rename or reorder cards do not re-enumerate; new and repointed sources do", () => {
  const a={id:"a",kind:"directory",path:"C:/A",x:10}, b={id:"b",kind:"smart-pdf"};
  assert.deepEqual([...desktopChangedPreviewIds([a,b],[b,{...a,x:20,title:"renamed"}])],[]);
  assert.deepEqual([...desktopChangedPreviewIds([a,b],[{...a,path:"C:/B"},b,{id:"c",kind:"all-apps"}])],["a","c"]);
});

test("late folder and subfolder results are discarded even after reopening the same card", async () => {
  const nav=desktopLatestNavigation(), applied=[];
  let release;
  const pending=new Promise(r=>release=r);
  async function open(p) {const current=nav.begin(); const value=await p; if(current()) applied.push(value);}
  const a=open(pending); await open(Promise.resolve("B")); release("A"); await a;
  const closed=nav.begin(); nav.cancel(); assert.equal(closed(),false);
  assert.deepEqual(applied,["B"]);
});

test("desktop entry point retains photo nodes and the newest folder when host replies out of order", async t => {
  const listeners={}, host={}, requests=[], timers=new Map();
  let id=0, filmBuilds=0, frame=0;
  const root={dataset:{},innerHTML:"",addEventListener:(type,cb)=>listeners[type]=cb};
  const film={dataset:{},set innerHTML(_value){filmBuilds++;},
    querySelectorAll:()=>[{dataset:{filmDur:"78"},scrollWidth:1200,style:{}}]};
  const document={documentElement:{style:{setProperty(){}}},getElementById:key=>
    key==="desktop-root"?root:key==="filmstrip-root"?film:null};
  const reply=(req,result)=>host.message({data:{type:"response",id:req.id,result}});
  const webview={addEventListener:(type,cb)=>host[type]=cb,postMessage(req){
    requests.push(req); if(req.cmd==="desktop.setInputFocus") reply(req,true);
  }};
  const cfg={desktop:{showClock:false,showCalendar:false,folders:[
    {id:"a",kind:"directory",path:"C:/A"},{id:"b",kind:"directory",path:"C:/B"}],
    filmstrip:{enabled:true,speed:1,photos:[{fileName:"frame_a.jpg"}]}}};
  const save=(key,value)=>{
    const old=Object.getOwnPropertyDescriptor(globalThis,key);
    Object.defineProperty(globalThis,key,{configurable:true,writable:true,value});
    t.after(()=>{if(old)Object.defineProperty(globalThis,key,old);else delete globalThis[key];});
  };
  save("document",document); save("window",{chrome:{webview},addEventListener(){}});
  save("navigator",{language:"en-US"});
  save("setTimeout",(fn,ms)=>{timers.set(++id,ms); return id;});
  save("clearTimeout",key=>timers.delete(key)); save("setInterval",()=>0);
  save("requestAnimationFrame",()=>++frame);save("cancelAnimationFrame",()=>{});
  const boot=bootDesktopCanvas(); reply(requests.find(r=>r.cmd==="desktop.init"),{config:cfg});
  await boot; assert.equal(filmBuilds,1);
  const adjusted=structuredClone(cfg); adjusted.desktop.filmstrip.speed=2.5;
  adjusted.desktop.folders[0].rect={x:100,y:200};
  host.message({data:{type:"event",event:"config.changed",payload:adjusted}});
  assert.equal(filmBuilds,1); assert.equal(requests.filter(r=>r.cmd==="desktop.listFolder").length,0);
  const click=id=>{const el={dataset:{act:"open-folder",id}};return listeners.click({
    stopPropagation(){},target:{closest:sel=>sel==="[data-act]"?el:null}
  });};
  const a=click("a"), b=click("b"); const calls=requests.filter(r=>r.cmd==="desktop.listFolder");
  assert.deepEqual(calls.map(x=>x.payload.path),["C:/A","C:/B"]);
  reply(calls[1],[{name:"newest-file.txt",fullPath:"C:/B/newest-file.txt"}]); await b;
  const newest=root.innerHTML; assert.match(newest,/newest-file\.txt/);
  reply(calls[0],[{name:"old-file.txt",fullPath:"C:/A/old-file.txt"}]); await a;
  assert.equal(root.innerHTML,newest); assert.equal(filmBuilds,1);
  assert.equal([...timers.values()].includes(8000),false);
});
