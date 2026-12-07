const advancedKeys=['categories','includeTags','excludeTags','languages'];
const advancedText=[['title',t("Название")],['description',t("Описание")],['author',t("Автор")],['uploader',t("Загрузил")]];
const advancedRanges=[['size',t("Размер основного файла, МБ"),2147483],['downloads',t("Загрузки"),2147483647],['endorsements',t("Одобрения"),2147483647]];
const advancedFlags=[['hideTranslations',t("Скрыть переводы")],['vortex',t("Поддержка Vortex")],['updated',t("Только обновлявшиеся моды")]];
let advancedFilters={},advancedFacets={},advancedDraft=null,advancedFacetLoading=false,advancedFacetError=false;
const advancedFacetCache=new Map();
function normalizeAdvanced(raw={}){
 const out={};
 for(const k of advancedKeys){
  const values=Array.isArray(raw?.[k])?raw[k]:[];
  const known=new Set();
  out[k]=values.filter(x=>typeof x==='string'&&x.trim()&&x.length<=120&&!known.has(x.toLowerCase())&&known.add(x.toLowerCase())).slice(0,100);
 }
 for(const [k] of advancedText){const v=raw?.[k];if(typeof v==='string'&&v.trim())out[k]=v.trim().slice(0,100);}
 for(const [k,,max] of advancedRanges)for(const edge of ['Min','Max']){
  const v=raw?.[k+edge];if(Number.isInteger(v)&&v>=0&&v<=max)out[k+edge]=v;
 }
 for(const [k] of advancedFlags)if(raw?.[k]===true)out[k]=true;
 if(['any','only'].includes(raw?.adult))out.adult=raw.adult;
 return out;
}
function filtersForEditor(){
 const current=normalizeAdvanced(advancedFilters);
 const category=$('catCategory').value||restoreCategory;
 if(category&&!current.categories.includes(category))current.categories.push(category);
 if(catalogTag&&!current.includeTags.includes(catalogTag))current.includeTags.push(catalogTag);
 return current;
}
function drawAdvancedSummary(){
 const out=$('catAdvancedSummary'),current=filtersForEditor(),items=[];
 const labels={categories:t("Категория"),includeTags:t("Тег +"),excludeTags:t("Тег −"),languages:t("Язык")};
 for(const k of advancedKeys)for(const v of current[k])items.push([labels[k]+': '+v,k,v]);
 for(const [k,label] of advancedText)if(current[k])items.push([label+': '+current[k],k]);
 for(const [k,label] of advancedFlags)if(current[k])items.push([label,k]);
 if(current.adult)items.push([current.adult==='only'?t("Только для взрослых"):t("Любой возрастной рейтинг"),'adult']);
 for(const [k,label] of advancedRanges){
  const min=current[k+'Min'],max=current[k+'Max'];
  if(min!=null||max!=null)items.push([label+': '+(min==null?t("любое"):catNum.format(min))+' — '+(max==null?t("любое"):catNum.format(max)),k,null,true]);
 }
 $('catAdvanced').textContent=items.length?t("Фильтры · ")+items.length:t("Расширенные фильтры");
 out.hidden=!items.length;
 out.replaceChildren(...items.map(([label,k,v,range])=>{
  const b=btn(label+' ×','advanced-chip',()=>{
   const next=filtersForEditor();
   if(range){delete next[k+'Min'];delete next[k+'Max'];}
   else if(v!=null)next[k]=next[k].filter(x=>x!==v);
   else delete next[k];
   commitAdvanced(next);
  });b.type='button';b.setAttribute('aria-label',t("Убрать: ")+label);return b;
 }));
}
function commitAdvanced(next){
 advancedFilters=normalizeAdvanced(next);
 $('catCategory').value='';restoreCategory=null;setTagText('');
 clearTimeout(catTimer);loadCatalog(0);
}
function catalogFacetState(d){
 advancedFacetLoading=false;advancedFacetError=!!d.error;
 if(!d.error){
  advancedFacets=d;advancedFacetCache.set(catGame,d);
  if(advancedFacetCache.size>20)advancedFacetCache.delete(advancedFacetCache.keys().next().value);
 }
 if($('catFilterDialog').open)fillCatalogFilterChoices();
}
function resetAdvancedFacets(){
 advancedFacetError=false;advancedFacets=advancedFacetCache.get(catGame)||{};advancedFacetLoading=true;
}
function makeCatalogFilterChoices(k,title,facet,searchHint){
 const section=el('section','filter-section');section.append(el('h3','',title));
 const search=el('input');search.type='search';search.placeholder=searchHint;search.setAttribute('aria-label',searchHint);
 const selected=el('div','filter-selections'),list=el('div','filter-options');list.setAttribute('role','group');list.setAttribute('aria-label',title);
 const base=advancedFacets[facet]||[];
 function repaint(){
  const q=search.value.trim().toLocaleLowerCase();
  const values=advancedDraft[k];
  selected.replaceChildren(...values.map(v=>{
   const b=btn(v+' ×','advanced-chip',()=>{advancedDraft[k]=advancedDraft[k].filter(x=>x!==v);repaint();search.focus();});b.type='button';b.title=t("Убрать ")+v;return b;
  }));
  selected.hidden=!values.length;
  const matches=base.filter(x=>typeof x.value==='string'&&x.value.toLocaleLowerCase().includes(q));
  list.replaceChildren(...matches.map(x=>{
   const row=el('label','filter-option'),ck=el('input');ck.type='checkbox';ck.checked=values.includes(x.value);ck.dataset.value=x.value;
   ck.onchange=()=>{
    if(ck.checked&&values.length>=100){ck.checked=false;notice(t("Можно выбрать до 100 значений в одной группе."));return;}
    advancedDraft[k]=ck.checked?[...values,x.value]:values.filter(v=>v!==x.value);
    const opposite=k==='includeTags'?'excludeTags':k==='excludeTags'?'includeTags':'';
    if(opposite&&ck.checked){advancedDraft[opposite]=advancedDraft[opposite].filter(v=>v!==x.value);const p=$('filterChoice-'+opposite);p?.refreshChoices?.();}
    repaint();[...list.querySelectorAll('input')].find(e=>e.dataset.value===x.value)?.focus({preventScroll:true});
   };
   row.append(ck,el('span','',x.label),el('small','',catNum.format(x.count)));return row;
  }));
  if(!matches.length)list.append(el('p','filter-hint',advancedFacetLoading?t("Загрузка…"):advancedFacetError?t("Не удалось загрузить список."):t("Нет совпадений.")));
 }
 section.id='filterChoice-'+k;section.refreshChoices=repaint;
 search.oninput=repaint;section.append(search,selected,list);repaint();return section;
}
function fillCatalogFilterChoices(){
 if(!advancedDraft)return;
 $('catFilterChoices').replaceChildren(
  makeCatalogFilterChoices('categories',t("Категории · любая из выбранных"),'categories',t("Найти категорию")),
  makeCatalogFilterChoices('languages',t("Языки · любой из выбранных"),'languages',t("Найти язык")),
  makeCatalogFilterChoices('includeTags',t("Включить теги · все выбранные"),'tags',t("Найти тег для включения")),
  makeCatalogFilterChoices('excludeTags',t("Исключить теги"),'tags',t("Найти тег для исключения"))
 );
 $('catFilterRetry').hidden=!advancedFacetError;
}
function renderAdvancedInputs(){
 const text=el('section','filter-section');text.append(el('h3','',t("Поиск по полям")));
 for(const [k,label] of advancedText){
  const input=el('input');input.type='search';input.maxLength=100;input.value=advancedDraft[k]||'';input.name=k;
  input.oninput=()=>advancedDraft[k]=input.value;
  const row=el('label','filter-label',label);row.append(input);text.append(row);
 }
 const limits=el('section','filter-section');limits.append(el('h3','',t("Числовые диапазоны")));
 for(const [k,label,max] of advancedRanges){
  const row=el('div','filter-range');row.append(el('span','',label));
  for(const [suffix,caption] of [['Min',t("От")],['Max',t("До")]]){
   const box=el('label','',caption),input=el('input');input.type='number';input.inputMode='numeric';input.min=0;input.max=max;input.step=1;input.name=k+suffix;
   input.value=advancedDraft[k+suffix]??'';input.placeholder=t("Нет");
   input.oninput=()=>{advancedDraft[k+suffix]=input.value===''?null:input.valueAsNumber;$('catFilterError').hidden=true;};
   box.append(input);row.append(box);
  }
  limits.append(row);
 }
 const attrs=el('section','filter-section');attrs.append(el('h3','',t("Дополнительно")));
 for(const [k,label] of advancedFlags){
  const row=el('label','filter-option'),ck=el('input');ck.type='checkbox';ck.name=k;ck.checked=!!advancedDraft[k];ck.onchange=()=>advancedDraft[k]=ck.checked;
  row.append(ck,el('span','',label));attrs.append(row);
 }
 const age=el('label','filter-label',t("Контент для взрослых")),select=el('select');select.name='adult';
 select.append(new Option(t("Скрыть"),'hide'),new Option(t("Любой"),'any'),new Option(t("Только для взрослых"),'only'));
 select.value=advancedDraft.adult||'hide';select.onchange=()=>advancedDraft.adult=select.value;
 age.append(select);attrs.append(age);
 $('catFilterInputs').replaceChildren(text,limits,attrs);
}
function openAdvancedFilters(){
 closeGamePicker();
 advancedDraft=filtersForEditor();$('catFilterError').hidden=true;fillCatalogFilterChoices();renderAdvancedInputs();
 $('catFilterDialog').showModal();$('catFilterClose').focus();
}
function applyAdvancedDraft(){
 const form=$('catFilterDialog');
 for(const [k,label] of advancedRanges){
  const min=advancedDraft[k+'Min'],max=advancedDraft[k+'Max'];
  const bad=[...form.querySelectorAll('input[type=number]')].find(x=>x.name.startsWith(k)&&!x.validity.valid);
  if(bad||(min!=null&&max!=null&&min>max)){
   const error=$('catFilterError');error.textContent=label+t(": проверь границы диапазона.");error.hidden=false;
   (bad||form.querySelector('[name="'+k+'Max"]')).focus();return;
  }
 }
 const next=normalizeAdvanced(advancedDraft);
 form.close();commitAdvanced(next);
}
$('catAdvanced').onclick=openAdvancedFilters;
$('catFilterClose').onclick=()=>$('catFilterDialog').close();
$('catFilterRetry').onclick=loadCatalogCategories;
$('catFilterApply').onclick=applyAdvancedDraft;
$('catFilterReset').onclick=()=>{advancedDraft=normalizeAdvanced();$('catFilterError').hidden=true;fillCatalogFilterChoices();renderAdvancedInputs();};
$('catFilterDialog').addEventListener('keydown',e=>{if(e.key==='Enter'&&e.target instanceof HTMLInputElement&&e.target.type!=='checkbox'){e.preventDefault();applyAdvancedDraft();}});
$('catFilterDialog').addEventListener('close',()=>{advancedDraft=null;$('catAdvanced').focus({preventScroll:true});});
