'use strict';
// A display-only subset of Markdown. Raw HTML is escaped; generated markup is
// passed through NexusDescription's allowlist and URL validation as well.
const CollectionMarkdown=(()=>{
 const escape=s=>s.replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'})[c]);
 const token=/(!?)\[([^\]\n]{0,255})\]\((https?:\/\/(?:[^\s()<>"']|\([^\s()<>"']*\)){1,2000})\)|\x60([^\x60\n]+)\x60|\*\*([^*\n]+)\*\*|__([^_\n]+)__|\*([^*\n]+)\*|_([^_\n]+)_/giu;
 function inline(text){
  let out='',i=0;
  for(const m of text.matchAll(token)){
   out+=escape(text.slice(i,m.index));
   if(m[3]){
    if(m[1])out+='<img src="'+escape(m[3])+'" alt="'+escape(m[2])+'">';
    else out+='<a href="'+escape(m[3])+'">'+escape(m[2])+'</a>';
   }else if(m[4])out+='<code>'+escape(m[4])+'</code>';
   else if(m[5]||m[6])out+='<strong>'+escape(m[5]||m[6])+'</strong>';
   else out+='<em>'+escape(m[7]||m[8]||'')+'</em>';
   i=m.index+m[0].length;
  }
  return out+escape(text.slice(i));
 }
 function markup(raw){
  const lines=String(raw||'').slice(0,200000).replace(/\r\n?/g,'\n').split('\n').slice(0,5000);
  let result='',para=[],list='',fence=null;
  function flush(){if(para.length){result+='<p>'+para.map(inline).join('<br>')+'</p>';para=[];}if(list){result+='</'+list+'>';list='';}}
  for(const source of lines){
   const line=source.trim();
   if(fence!==null){if(/^(?:\x60{3,}|~{3,})$/.test(line)){result+='<pre><code>'+escape(fence.join('\n'))+'</code></pre>';fence=null;}else fence.push(source);continue;}
   if(/^(?:\x60{3,}|~{3,})[a-z0-9_-]*$/i.test(line)){flush();fence=[];continue;}
   if(!line){flush();continue;}
   const h=line.match(/^(#{1,6})\s+(.+)/),item=line.match(/^([-+*]|\d{1,5}[.)])\s+(.+)/);
   if(h){flush();const tag='h'+Math.max(3,h[1].length);result+='<'+tag+'>'+inline(h[2])+'</'+tag+'>';continue;}
   if(/^([-*_])(?:\s*\1){2,}$/.test(line)){flush();result+='<hr>';continue;}
   if(/^>\s*/.test(line)){flush();result+='<blockquote>'+inline(line.replace(/^>\s*/,''))+'</blockquote>';continue;}
   if(item){const type=/^\d/.test(item[1])?'ol':'ul';if(list!==type){flush();list=type;result+='<'+type+'>';}result+='<li>'+inline(item[2])+'</li>';continue;}
   if(list)flush();para.push(line);
  }
  flush();if(fence!==null)result+='<pre><code>'+escape(fence.join('\n'))+'</code></pre>';
  return result;
 }
 return {markup};
})();
