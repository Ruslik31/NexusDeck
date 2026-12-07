'use strict';
const fs=require('node:fs');
const path=require('node:path');
const assert=require('node:assert/strict');
const root=path.join(__dirname,'..');
const read=file=>JSON.parse(fs.readFileSync(path.join(root,file),'utf8').replace(/^\uFEFF/,''));
const files=read('ui/locales/available.json');
assert.equal(new Set(files).size,files.length);
assert(files.includes('ru')&&files.includes('en'));
assert(files.length>=15&&files.length<=20,'Release must include 15–20 locales');
const ui=read('localization/ui-source.json').map(x=>x.source);
const native=Object.keys(read('localization/native-source.json'));
const preferences=Object.keys(read('localization/preferences-source.json'));
const expected=new Set([...ui,...native,...preferences]);
const placeholders=x=>[...x.matchAll(/\{[0-9a-z_]+\}/gi)].map(m=>m[0]).sort();
for(const language of files){
 assert.doesNotThrow(()=>new Intl.DateTimeFormat(language).format(new Date(0)));
 assert.doesNotThrow(()=>new Intl.NumberFormat(language).format(12345));
 if(language==='ru')continue;
 const messages=read('ui/locales/'+language+'.json');
 assert(!Array.isArray(messages)&&messages&&typeof messages==='object',language+': flat message map required');
 for(const key of expected){
  assert(Object.hasOwn(messages,key)&&typeof messages[key]==='string'&&messages[key].trim(),language+': missing '+key);
  assert.deepEqual(placeholders(messages[key]),placeholders(key),language+': altered placeholders '+key);
  assert(!/\uFFFD/.test(messages[key]),language+': replacement character in '+key);
  assert(!/<script\b/i.test(messages[key]),language+': executable content in '+key);
 }
}
console.log(files.length+' locales validated; '+expected.size+' unique source keys per translated locale.');
