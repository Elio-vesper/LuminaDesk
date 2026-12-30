import test from "node:test";
import assert from "node:assert/strict";
import { createFilmstripMotionClock, filmstripOffset } from "../src/desktop-filmstrip.mjs";
import { desktopChangedPreviewIds, desktopLatestNavigation } from "../src/desktop-main.mjs";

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
