// simge.png dosyasından Windows (.ico) ve Mac (.icns, menu.png) simgelerini üretir: node uret.js (ffmpeg gerekir)
const {execFileSync}=require("child_process"),fs=require("fs"),path=require("path");
const dir=__dirname,mac=path.join(dir,"..","mac"),src=path.join(dir,"simge.png");
const ff=(args,input)=>execFileSync("ffmpeg",["-v","error",...args],{input,maxBuffer:1<<28});
const CROP="496:496:7:7"; // tuşu saran kare; çevresi saydam
// Saydam kenarlarda renk bulaşmasın diye küçültme, alfa ile çarpılmış renklerle yapılır.
const tile=size=>ff(["-i",src,"-vf",`crop=${CROP},format=gbrap,premultiply=inplace=1,scale=${size}:${size}:flags=${size>496?"lanczos":"area"}+accurate_rnd,unpremultiply=inplace=1${size<=32?",format=yuva444p,unsharp=3:3:0.8":""},format=rgba`,"-f","rawvideo","-"]);
const pad=(b,size,full)=>{const o=Buffer.alloc(full*full*4),m=(full-size)>>1;for(let y=0;y<size;y++)b.copy(o,((y+m)*full+m)*4,y*size*4,(y+1)*size*4);return o};
const png=(b,s)=>ff(["-f","rawvideo","-pix_fmt","rgba","-s",`${s}x${s}`,"-i","-","-frames:v","1","-c:v","png","-f","image2pipe","-"],b);
const bmp=(b,s)=>{const mask=Math.ceil(s/32)*4*s,o=Buffer.alloc(40+s*s*4+mask);o.writeUInt32LE(40,0);o.writeInt32LE(s,4);o.writeInt32LE(s*2,8);o.writeUInt16LE(1,12);o.writeUInt16LE(32,14);
  for(let y=0;y<s;y++)for(let x=0;x<s;x++){const i=(y*s+x)*4,j=40+((s-1-y)*s+x)*4;o[j]=b[i+2];o[j+1]=b[i+1];o[j+2]=b[i];o[j+3]=b[i+3]}return o};
const sizes=[16,20,24,32,40,48,64,256],imgs=sizes.map(s=>s===256?png(tile(s),s):bmp(tile(s),s));
const head=Buffer.alloc(6+16*sizes.length);head.writeUInt16LE(1,2);head.writeUInt16LE(sizes.length,4);let off=head.length;
sizes.forEach((s,i)=>{const p=6+16*i;head[p]=head[p+1]=s&255;head.writeUInt16LE(1,p+4);head.writeUInt16LE(32,p+6);head.writeUInt32LE(imgs[i].length,p+8);head.writeUInt32LE(off,p+12);off+=imgs[i].length});
fs.writeFileSync(path.join(dir,"TusSesi.ico"),Buffer.concat([head,...imgs]));
const chunks=[["ic07",128],["ic08",256],["ic09",512],["ic10",1024],["ic11",32],["ic12",64],["ic13",256],["ic14",512]].map(([t,s])=>{
  const inner=Math.round(s*0.9/2)*2,d=png(pad(tile(inner),inner,s),s),h=Buffer.alloc(8);h.write(t,0,"latin1");h.writeUInt32BE(d.length+8,4);return Buffer.concat([h,d])});
const body=Buffer.concat(chunks),h=Buffer.alloc(8);h.write("icns",0,"latin1");h.writeUInt32BE(body.length+8,4);
fs.writeFileSync(path.join(mac,"TusSesi.icns"),Buffer.concat([h,body]));
fs.writeFileSync(path.join(mac,"menu.png"),png(tile(36),36));
if(process.argv[2]){ // önizleme: bütün boylar koyu ve açık zeminde
  const W=760,H=560,o=Buffer.alloc(W*H*4);for(let y=0;y<H;y++)for(let x=0;x<W;x++)o.set(y<H/2?[28,28,28,255]:[240,240,240,255],(y*W+x)*4);
  const put=(b,s,X,Y,k)=>{for(let y=0;y<s*k;y++)for(let x=0;x<s*k;x++){const i=((y/k|0)*s+(x/k|0))*4,j=((Y+y)*W+X+x)*4,a=b[i+3]/255;for(let c=0;c<3;c++)o[j+c]=Math.round(b[i+c]*a+o[j+c]*(1-a))}};
  for(const Y of[8,288]){put(tile(256),256,8,Y,1);let x=280;for(const s of[16,24,32,64]){put(tile(s),s,x,Y,1);x+=s+16}x=280;for(const s of[16,20,24]){put(tile(s),s,x,Y+90,6);x+=s*6+12}}
  fs.writeFileSync(process.argv[2],ff(["-f","rawvideo","-pix_fmt","rgba","-s",`${W}x${H}`,"-i","-","-frames:v","1","-c:v","png","-f","image2pipe","-"],o));
}
