import React,{useId} from 'react';
import PsdLayers from './PsdLayers';
import {defaults,briefForPreset,tileEstimate} from './model';

export const rendererName=provider=>provider==='nano'?'Nano Banana 3':'GPT Image';
export const passLabels={psd:'layeredPsd',depth:'depthMap',normals:'normalMap',segmentation:'segmentationMap'};

export default function GenerationForm({node,input,step,t,patch,FieldTitle,Slider,scoped=[],onDraw,defaultRenderer}){
 const layers=input?.original?input.source?.layers:null;
 const provider=node.params.renderProvider||'default';
 const nano=(provider==='default'?defaultRenderer:provider)==='nano';
 const passes=node.params.nanoPasses||[];
 const outputsHint=useId();
 const region=scoped.some(a=>a.kind==='edit'&&(a.raster||a.closed&&a.points?.length>=3)&&a.enabled!==false),scope=node.params.editScope==='auto'||!node.params.editScope?(scoped.some(a=>a.kind==='edit'&&a.enabled!==false)?'local':'whole'):node.params.editScope;
 return <>
  <label className="field"><FieldTitle label={t('renderEngine')} t={t} onReset={()=>patch({renderProvider:'default'})}/>
    <select value={provider} onChange={e=>{const renderProvider=e.target.value;patch({renderProvider,...((renderProvider==='default'?defaultRenderer:renderProvider)==='nano'?{generationStage:'whole'}:{})});}}>
      <option value="default">{t('defaultRenderer')} · {rendererName(defaultRenderer)}</option><option value="gpt">GPT Image</option><option value="nano">Nano Banana 3</option>
    </select>
  </label>
  {nano&&<><div className="fieldPair">
    <label className="field">{t('output')}<select value={node.params.nanoSize} onChange={e=>patch({nanoSize:Number(e.target.value)})}>{[1024,2048,4096].map((size,i)=><option key={size} value={size}>{i===2?4:i+1}K</option>)}</select></label>
    <label className="field">{t('modelThinking')}<select value={node.params.nanoThinking} onChange={e=>patch({nanoThinking:e.target.value})}>{['minimal','medium','high'].map(level=><option key={level} value={level}>{t(level)}</option>)}</select></label>
  </div>
  <fieldset className="advancedParameters" aria-describedby={outputsHint}><legend>{t('extraOutputs')}</legend>
    <p id={outputsHint} className="hint">{t('estimatedOutputs')}</p>
    {Object.entries(passLabels).map(([key,label])=><label className="checkField" key={key}><input type="checkbox" checked={passes.includes(key)} onChange={e=>patch({nanoPasses:e.target.checked?[...passes,key]:passes.filter(p=>p!==key)})}/>{t(label)}</label>)}
  </fieldset></>}
  <label className="field"><FieldTitle label={t('brief')} t={t} onReset={()=>patch({prompt:''})}/><textarea rows={5} maxLength={16000} placeholder={t('briefHint')} value={node.params.prompt} onChange={e=>patch({prompt:e.target.value})}/></label>
  {step==='whole'&&<section className="editScope"><label className="field"><FieldTitle label={t('editScope')} t={t} onReset={()=>patch({editScope:'auto'})}/><select aria-label={t('editScope')} value={scope} onChange={e=>patch({editScope:e.target.value})}><option value="whole">{t('scopeWhole')}</option><option value="local">{t('scopeLocal')}</option></select></label><p className="hint">{t(scope==='whole'?'scopeWholeHint':region?'scopeLocalHint':'scopeNeedsRegion')}</p>{scope==='local'&&<button onClick={onDraw}>{t('drawEditRegion')}</button>}</section>}
  {step==='detail'&&node.params.outputSize<Math.max(input?.width||0,input?.height||0)&&<p className="hint" role="status">{t('smallerOutput')}</p>}
  {step==='whole'?<label className="field"><FieldTitle label={t('preset')} t={t} onReset={()=>patch(briefForPreset(node.params,defaults.preset))}/><select value={node.params.preset} onChange={e=>patch(briefForPreset(node.params,e.target.value))}>{['faithful','detail','concept'].map(k=><option key={k} value={k}>{t(k)}</option>)}</select></label>:<><p className="taskPurpose">{t('hdPurpose')}</p><label className="field"><FieldTitle label={t('output')} t={t} onReset={()=>patch({outputSize:defaults.outputSize})}/><select value={node.params.outputSize} onChange={e=>patch({outputSize:Number(e.target.value)})}>{[1024,2048,4096].map(v=><option key={v}>{v}</option>)}</select></label><p className="hint">{t('tileEstimate')} · {tileEstimate(node)}</p></>}
  {layers&&step==='whole'&&<PsdLayers layers={layers} params={node.params} patch={patch} t={t}/>}
  <details className="advancedParameters"><summary>{t('advancedGeneration')}</summary>
   <div className="stageSwitch"><button className={step==='whole'?'active':''} onClick={()=>patch({generationStage:'whole'})}>{t('whole')}</button><button className={step==='detail'?'active':''} disabled={nano||node.original||input?.original} onClick={()=>patch({generationStage:'detail'})}>{t('detailStage')}</button><ResetStage t={t} FieldTitle={FieldTitle} patch={patch}/></div>
   {step==='whole'?<><Slider t={t} onReset={()=>patch({detail:defaults.detail})} label={t('detailAmount')} value={node.params.detail} onChange={detail=>patch({detail})}/><Slider t={t} onReset={()=>patch({freedom:defaults.freedom})} label={t('freedom')} value={node.params.freedom} onChange={freedom=>patch({freedom})}/><p className="hint">{t('qualitative')}</p></>:<><div className="fieldPair"><label className="field"><FieldTitle label={t('tile')} t={t} onReset={()=>patch({tileSize:defaults.tileSize})}/><select value={node.params.tileSize} onChange={e=>{const tileSize=Number(e.target.value);patch({tileSize,overlap:node.params.overlap*2>=tileSize?128:node.params.overlap});}}>{[512,1024,1536,2048].map(v=><option key={v}>{v}</option>)}</select></label><label className="field"><FieldTitle label={t('overlap')} t={t} onReset={()=>patch({overlap:defaults.overlap})}/><select value={node.params.overlap} onChange={e=>patch({overlap:Number(e.target.value)})}>{[32,64,128,256].map(v=><option key={v} disabled={v*2>=node.params.tileSize}>{v}</option>)}</select></label></div><p className="hint">{t('anchorHint')}</p></>}
   <Slider t={t} onReset={()=>patch({edgeGuard:defaults.edgeGuard})} label={t('edgeGuard')} value={node.params.edgeGuard} max={3} suffix=" px" onChange={edgeGuard=>patch({edgeGuard})}/>

   <button className="resetAll" title={t('resetAllHint')} onClick={()=>patch({...defaults,prompt:node.params.prompt,roles:{},layerParticipation:{}})}>{t('resetAll')}</button>
  </details>
 </>;
}
function ResetStage({t,FieldTitle,patch}){return <FieldTitle label="" t={t} onReset={()=>patch({generationStage:defaults.generationStage})}/>;}
