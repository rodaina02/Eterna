(() => {
    "use strict";
    const hero=document.querySelector("[data-hero]");
    const mark=hero?.querySelector("[data-hero-mark]");
    const sculpture=hero?.querySelector("[data-e-sculpture]");
    const object=hero?.querySelector("[data-e-object]");
    const controls=hero?.querySelector("[data-e-controls]");
    const status=controls?.querySelector("[data-e-status]");
    const reduced=matchMedia("(prefers-reduced-motion: reduce)");
    let enabled=false, yaw=0, pitch=0, drag=null;
    const clamp=(value,min,max)=>Math.max(min,Math.min(max,value));
    function paint() {
        const rotated=Math.abs(yaw)>0.01||Math.abs(pitch)>0.01;
        mark.classList.toggle("e-rotated",rotated);
        sculpture.hidden=!rotated;
        object.style.setProperty("--e-yaw",yaw+"deg");
        object.style.setProperty("--e-pitch",pitch+"deg");
    }
    let tween,velocity=0,stamp=0;
    function settle(to,up=0,duration=.46){
        tween?.kill();
        if(reduced.matches||!window.gsap){yaw=to;pitch=up;paint();return}
        const pose={yaw,pitch};
        tween=gsap.to(pose,{yaw:to,pitch:up,duration,ease:"power3.out",onUpdate(){yaw=pose.yaw;pitch=pose.pitch;paint()}});
    }
    function reset(announce=false) {
        tween?.kill();yaw=0;pitch=0;drag=null;
        mark.classList.remove("e-dragging");
        paint();
        if(announce)status.textContent="Eterna mark returned to its original orientation.";
    }
    function rotate(delta) {
        if(!enabled)return;
        settle(clamp(yaw+delta,-43,43),pitch,.25);
        status.textContent="Eterna mark turned "+Math.round(Math.abs(clamp(yaw+(reduced.matches?0:delta),-43,43)))+" degrees "+(yaw<0?"left":"right")+".";
    }
    function enable() {
        enabled=true;mark.classList.add("e-ready");controls.hidden=false;
        controls.querySelector(".e-instruction").textContent=reduced.matches?"Turn E with controls":"Drag to turn";
    }
    function disable() {
        enabled=false;controls.hidden=true;mark.classList.remove("e-ready");reset();
    }
    if(mark&&sculpture&&object&&controls&&CSS.supports("transform-style","preserve-3d")&&CSS.supports("mask-image","url(x)")) {
        // Physical thickness is intentionally illustrative. The exact alpha silhouette is the
        // same canonical PNG used by the production draw mask; no contour tracing or new mark.
        for(let i=0;i<=24;i++){
            const layer=document.createElement("span");
            layer.className="e-sculpture__layer";
            layer.style.setProperty("--e-layer-z",String(i/24-.5));
            const color=i===24?"#cdea80":i===0?"#a6c965":i%2?"#738b43":"#829e49";
            layer.style.setProperty("--e-layer-color",color);
            object.append(layer);
        }
        controls.querySelectorAll("[data-e-turn]").forEach(b=>b.addEventListener("click",()=>rotate(Number(b.dataset.eTurn)*15)));
        controls.querySelector("[data-e-reset]").addEventListener("click",()=>reset(true));
        controls.addEventListener("keydown",e=>{
            if(e.key==="ArrowLeft"||e.key==="ArrowRight"){e.preventDefault();rotate(e.key==="ArrowLeft"?-15:15)}
            if(e.key==="Home"||e.key==="Escape"){e.preventDefault();reset(true)}
        });
        mark.addEventListener("pointerdown",e=>{
            if(!enabled||reduced.matches||!e.isPrimary||e.button!==0)return;
            if(e.pointerType==="mouse")e.preventDefault();tween?.kill();velocity=0;stamp=e.timeStamp;drag={id:e.pointerId,x:e.clientX,y:e.clientY,yaw,pitch,active:false};
        });
        mark.addEventListener("pointermove",e=>{
            if(!drag||drag.id!==e.pointerId)return;
            const dx=e.clientX-drag.x,dy=e.clientY-drag.y;
            if(!drag.active){
                if(Math.abs(dx)<6&&Math.abs(dy)<6)return;
                if(e.pointerType==="touch"&&Math.abs(dy)>Math.abs(dx)){drag=null;return}
                drag.active=true;mark.setPointerCapture(e.pointerId);mark.classList.add("e-dragging");
            }
            const next=clamp(drag.yaw+dx*.24,-43,43);
            velocity=(next-yaw)/Math.max(12,e.timeStamp-stamp);stamp=e.timeStamp;yaw=next;
            pitch=clamp(drag.pitch-dy*.13,-18,18);paint();
        });
        const finish=e=>{
            if(!drag||e.pointerId!==drag.id)return;
            if(drag.active&&e.type==="pointerup"&&e.timeStamp-stamp<100)settle(clamp(yaw+clamp(velocity*65,-9,9),-43,43),pitch*.85);
            if(mark.hasPointerCapture(e.pointerId))mark.releasePointerCapture(e.pointerId);
            drag=null;mark.classList.remove("e-dragging");
        };
        ["pointerup","pointercancel","lostpointercapture"].forEach(name=>mark.addEventListener(name,finish));
        mark.addEventListener("dragstart",e=>e.preventDefault());
        window.addEventListener("pointerup",finish);
        // Give the unchanged scroll-exit animation its canonical original image.
        window.addEventListener("scroll",()=>{
            if(window.scrollY>8&&(yaw||pitch)&&!drag)reset();
        },{passive:true});
        reduced.addEventListener("change",()=>{reset();if(enabled)enable()});
        if(window.Eterna?.motion){
            window.Eterna.motion.use("home-e-rotation",ctx=>({
                initStatic(){enable();return disable},
                init(){
                    // Production intro's last cue completes at 2.22 seconds; same GSAP clock.
                    const unlock=ctx.gsap.delayedCall(2.24,()=>{enable();if(!scrollY&&!reduced.matches){const pose={angle:0};tween=gsap.to(pose,{angle:8,duration:.4,repeat:1,yoyo:true,ease:"sine.inOut",onUpdate(){yaw=pose.angle;pitch=pose.angle*.25;paint()}})}});
                    return ()=>{unlock.kill();disable()};
                }
            }));
        }else enable();
    }
    // Close the overlay when following same-page links.
    const navTrigger=document.querySelector("[data-nav-trigger]");
    document.querySelectorAll("[data-nav-overlay] a[href^='#']").forEach(a=>a.addEventListener("click",()=>{
        if(navTrigger.getAttribute("aria-expanded")==="true")navTrigger.click();
    }));
})();
(()=>{
const one=s=>document.querySelector(s),all=s=>[...document.querySelectorAll(s)];
const reduced=matchMedia("(prefers-reduced-motion: reduce)");
const peek=one(".peek"),words=all(".word");
function reveal(i){
  words.forEach((w,j)=>w.setAttribute("aria-expanded",String(i===j)));
  peek.hidden=i<0;
  if(i<0)return;
  peek.querySelector("small").textContent=["Studio · Design","Workflow concept","Storefront concept"][i];
  const frame=peek.querySelector("div");
  frame.className=["office","pipeline","product"][i];
  frame.textContent=i===1?"AI → Review":"";
  if(!reduced.matches)peek.animate([{opacity:0,transform:"translateY(14px) rotate(1deg)"},{opacity:1,transform:"rotate(-7deg)"}],{duration:240,easing:"ease-out"});
}
words.forEach((w,i)=>{
  w.onpointerenter=e=>{if(e.pointerType==="mouse")reveal(i)};
  w.onpointerleave=e=>{if(e.pointerType==="mouse")reveal(-1)};
  w.onfocus=()=>{if(w.matches(":focus-visible"))reveal(i)};
  w.onblur=()=>reveal(-1);
  w.onclick=e=>reveal(e.pointerType==="touch"&&!peek.hidden&&w.getAttribute("aria-expanded")==="true"?-1:i);
});
document.addEventListener("pointerdown",e=>{if(!e.target.closest(".word"))reveal(-1)});
document.addEventListener("keydown",e=>{if(e.key==="Escape")reveal(-1)});
const dialog=one("[data-concept-dialog]"),ex=one("[data-concept-exhibit]");
function expand(){const copy=ex.cloneNode(true);copy.removeAttribute("data-concept-exhibit");dialog.querySelector(".large").replaceChildren(copy);dialog.showModal()}
one(".launch").onclick=expand;ex.onclick=expand;one(".close").onclick=()=>dialog.close();
dialog.onclose=()=>one(".launch").focus({preventScroll:true});
const states=[
["Incoming request","“Can I move my delivery to Friday?”","A customer asks to change a delivery date."],
["Extracted details","Delivery change · Friday","The assistant identifies the request and drafts a reply."],
["Human review","Confirm Friday’s availability","Check the schedule and approve the change before sending."],
["Simulated action","“Your Friday delivery is confirmed.”","The approved reply is ready. No message was sent."]];
const buttons=all(".route button"),output=one(".output"),next=one("#step");
let current=0;
function show(i){
  current=i;
  buttons.forEach((b,j)=>{b.setAttribute("aria-current",i===j?"step":"false");b.classList.toggle("done",j<i)});
  [...output.children].forEach((n,k)=>n.textContent=states[i][k]);
  next.textContent=["Next step →","Review draft →","Approve demo →","Restart ↺"][i];
  if(!reduced.matches)output.animate([{opacity:.7,transform:"translateY(6px)"},{opacity:1,transform:"none"}],{duration:280});
}
buttons.forEach((b,i)=>b.onclick=()=>show(i));next.onclick=()=>show((current+1)%4);show(0);
if(window.gsap&&window.ScrollTrigger){
  gsap.matchMedia().add("(prefers-reduced-motion: no-preference)",()=>{
    gsap.fromTo(".curve",{yPercent:-20,opacity:.28},{yPercent:22,opacity:0,ease:"none",scrollTrigger:{trigger:"#work",start:"top bottom",end:"top top",scrub:.35}});
    for(const target of all(".study,.studio img,.demo,.last"))gsap.from(target,{y:28,opacity:.72,ease:"none",scrollTrigger:{trigger:target,start:"top bottom",end:"top 65%",scrub:.25}});
  });
  all("details").forEach(d=>d.ontoggle=()=>ScrollTrigger.refresh());
}
})();

