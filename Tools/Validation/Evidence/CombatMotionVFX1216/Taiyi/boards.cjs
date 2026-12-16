const fs=require("fs"),path=require('path'),{chromium}=require("playwright");
const cards=require('./cards.json');
(async()=>{
 const b=await chromium.launch({channel:'chrome',headless:true,args:['--disable-gpu']});
 try{
 const page=await b.newPage({viewport:{width:1800,height:1320},deviceScaleFactor:1.25});
 fs.mkdirSync(__dirname+'/boards',{recursive:true});
 for(const [i,title,key,lead,axis,limit,ts,stage,purpose,side] of cards){
  const id='TY'+('0'+i).slice(-2);
  const file=__dirname+'/boards/'+id+'.png';
  if(fs.existsSync(file)||!fs.existsSync(__dirname+'/stills/'+id+'-4.png')||!fs.existsSync(__dirname+'/stills/'+id+'-5.png'))continue;
  let panels='';
  for(let j=0;j<6;j++){
   const k=j<5?j:side;
   const src=fs.readFileSync(__dirname+'/stills/'+id+'-'+j+'.png').toString('base64');
   panels+='<section class="'+(j===5?'detail':'')+'"><img src="data:image/png;base64,'+src+'"><label>'+(j===5?'斜侧':('0'+(k+1)))+'</label><time>'+ts[k]+' s</time><footer><strong>'+(j===5?'侧面核对':stage[k])+'</strong><span>'+(j===5?axis:purpose[k])+'</span></footer></section>';
  }
  await page.setContent(`<!doctype html><meta charset="utf-8"><style>
 *{box-sizing:border-box}body{margin:0;padding:30px 42px;background:#0c191d;color:#f2e7ce;font:24px 'Microsoft YaHei';letter-spacing:1px}
 header,footer,aside{display:flex;align-items:center;justify-content:space-between}
 header{height:100px}b{font-size:44px;font-weight:600;letter-spacing:3px}em{font:600 22px 'Segoe UI';color:#debc7d;margin-left:22px}header span{display:block;font-size:20px;color:#88b7b2;margin-top:6px}
 p{max-width:890px;text-align:right;font-size:25px;line-height:1.5}main{display:grid;grid-template-columns:repeat(3,1fr);gap:15px;margin-top:18px}
 section{height:514px;position:relative;overflow:hidden;background:#1a292b;border-radius:6px}img{width:100%;height:100%;object-fit:cover;position:absolute;bottom:30px;object-position:50% 51%}
 label,time{position:absolute;top:14px;color:#f6d298;font:600 22px Consolas}label{left:18px;border-left:4px solid #e6b05a;padding:2px 10px}time{right:18px}footer{position:absolute;width:100%;bottom:0;padding:0 18px;height:66px;background:#1a2b30}strong{font-size:24px;color:#f3ce92}footer span{font-size:19px;color:#efebdf;letter-spacing:0}
 .detail footer{background:#20403f}.detail label,.detail time,.detail strong{color:#abe8d7}.detail label{font:600 19px 'Microsoft YaHei';border-color:#8acebd}
 aside{font-size:20px;color:#a9bfbc;height:85px;letter-spacing:0}aside span:last-child{color:#d3b17a}
 </style><header><div><b>${id}　${title}</b><em>${key}</em><span>考工律度　 /　 太仪负衡偶　　 静态姿态提案　 C01</span></div><p>${lead}</p></header><main>${panels}</main><aside><span>${limit}</span><span>前五格为玩家正视　 /　 末格为斜侧复核</span></aside>`);
  await page.evaluate(()=>Promise.all([...document.images].map(i=>i.decode())));await page.screenshot({path:file});console.log(id);
 }
 }finally{await b.close()}
})();
