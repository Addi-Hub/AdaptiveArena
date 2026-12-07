"""Experimental on-policy human adaptation service for opt-in adaptive sessions.

JSON-lines TCP on loopback only. No self-play, imitation or automatic buffer-fill updates.
Run with the pinned adaptive-arena Python environment. Checkpoints are trusted local files.
"""
import argparse,copy,hashlib,json,math,os,re,socket,tempfile,shutil
from pathlib import Path
import numpy as np
import torch
from mlagents_envs.base_env import ObservationSpec,DimensionProperty,ObservationType,ActionSpec,BehaviorSpec
from mlagents.trainers.settings import NetworkSettings
from mlagents.trainers.torch_entities.networks import SimpleActor,ValueNetwork
from mlagents.trainers.torch_entities.agent_action import AgentAction
from mlagents.trainers.policy.torch_policy import TorchPolicy
from mlagents.trainers.torch_entities.model_serialization import ModelSerializer

SOURCE_SHA='113ac16a6d1daa8012accc048e948c9c3910eb923fb4ad17128443713802187e'
REWARD_KEYS={'damage','dodge','facing','approach','terminal'}
def sha(path):return hashlib.sha256(Path(path).read_bytes()).hexdigest()
def finite(values,n):
    a=np.asarray(values,dtype=np.float32)
    if a.shape!=(n,) or not np.isfinite(a).all():raise ValueError('Wrong shape or non-finite vector')
    return a
def safe_id(s):
    if not isinstance(s,str) or not re.fullmatch(r'[A-Za-z0-9_-]{1,100}',s):raise ValueError('Invalid identity')
    return s
def state_hash(module):
    h=hashlib.sha256()
    for k,v in sorted(module.state_dict().items()):h.update(k.encode());h.update(v.detach().numpy().tobytes())
    return h.hexdigest()

def gae_returns(rows):
    advantages=np.zeros(len(rows),np.float32);gae=0.
    for i in range(len(rows)-1,-1,-1):
        r=rows[i];continuation=0. if r['terminal'] else 1.
        delta=r['reward']+.999*continuation*r['nextValue']-r['value']
        gae=delta+.999*.95*continuation*gae;advantages[i]=gae
    return advantages,advantages+np.array([r['value'] for r in rows],np.float32)

class AdaptiveBridge:
    def __init__(self,checkpoint,output,seed=7117,resume_from=None):
        if sha(checkpoint)!=SOURCE_SHA:raise ValueError('Unrecognized frozen source checkpoint')
        self.output=Path(output);self.output.mkdir(parents=True,exist_ok=True)
        if any(self.output.iterdir()):raise ValueError('Use a new empty adaptation session directory')
        torch.set_num_threads(4);torch.manual_seed(seed);self.rng=np.random.default_rng(seed)
        obs=[ObservationSpec((39,),(DimensionProperty.NONE,),ObservationType.DEFAULT,'VectorSensor')]
        spec=BehaviorSpec(obs,ActionSpec(3,(5,)));settings=NetworkSettings(normalize=True,hidden_units=256,num_layers=2)
        self.policy=TorchPolicy(seed,spec,settings,SimpleActor,{})
        self.actor=self.policy.actor
        self.critic=ValueNetwork(['extrinsic'],obs,settings)
        source=torch.load(checkpoint,map_location='cpu')
        self.actor.load_state_dict(source['Policy'],strict=True);self.critic.load_state_dict(source['Optimizer:critic'],strict=True)
        self.policy.set_step(5000494)
        self.optim=torch.optim.Adam([p for p in list(self.actor.parameters())+list(self.critic.parameters()) if p.requires_grad],lr=1e-5)
        self.version=0;self.active=None;self.pending=None;self.batch=[];self.closed=set();self.seen=set()
        self.settings=dict(learningRate=1e-5,clip=.1,epochs=1,minibatch=128,gamma=.999,gaeLambda=.95,entropyCoefficient=.001,maxGradientNorm=.5,targetKL=.01,minimumTransitions=256,maximumUpdateTransitions=100000,normalization='frozen',returnEstimation='full-completed-match GAE')
        self.source=Path(checkpoint);self.source_before=sha(checkpoint);self.poisoned=False
        parent=self.restore(resume_from) if resume_from is not None else None
        self.log({'kind':'session','schema':1,'seed':seed,'sourceSha256':SOURCE_SHA,'policyTransform':'reflect-right-start-v1','observationSchema':'attack-cues-v2','mode':'experimental-stochastic-human-PPO','weights':state_hash(self.actor),'settings':self.settings,'initialVersion':self.version,'resumeFrom':parent,'collection':'fresh completed matches only; prior rollouts not replayed'})

    def restore(self,folder):
        folder=Path(folder).resolve()
        marker=json.loads((folder/'COMMITTED.json').read_text(encoding='utf8'))
        version=marker['version']
        if type(version) is not int or version<1 or folder.name!=f'version-{version:04d}':raise ValueError('Invalid committed version identity')
        for name,key in [('checkpoint.pt','checkpointSha256'),('ArenaDuel.onnx','onnxSha256')]:
            if sha(folder/name)!=marker[key]:raise ValueError('Committed model hash mismatch')
        report=json.loads((folder/'update.json').read_text(encoding='utf8'))
        if report['version']!=version or report['settings']!=self.settings:raise ValueError('Resume settings or version mismatch')
        if any(report[k]!=marker[k] for k in ['checkpointSha256','onnxSha256']):raise ValueError('Update manifest mismatch')
        with (folder.parent/'rollouts.jsonl').open(encoding='utf8') as f:header=json.loads(next(f))
        if header.get('sourceSha256')!=SOURCE_SHA or header.get('policyTransform')!='reflect-right-start-v1' or header.get('observationSchema')!='attack-cues-v2':raise ValueError('Resume source/schema provenance mismatch')
        saved=torch.load(folder/'checkpoint.pt',map_location='cpu')
        if saved['adaptationVersion']!=version:raise ValueError('Checkpoint version mismatch')
        self.actor.load_state_dict(saved['Policy'],strict=True);self.critic.load_state_dict(saved['Optimizer:critic'],strict=True)
        self.policy.global_step.load_state_dict(saved['global_step'])
        self.optim.load_state_dict(saved['adaptationOptimizer'])
        if state_hash(self.actor)!=report['actorAfter']:raise ValueError('Restored actor identity mismatch')
        if not all(torch.isfinite(p).all() for p in list(self.actor.parameters())+list(self.critic.parameters())):raise ValueError('Non-finite restored weights')
        self.version=version
        return {'version':version,'directory':str(folder),'checkpointSha256':marker['checkpointSha256'],'optimizer':'restored','rng':'new session seed; not an exact random-stream continuation'}

    def log(self,row):
        with (self.output/'rollouts.jsonl').open('a',encoding='utf8') as f:f.write(json.dumps(row,allow_nan=False)+'\n')

    def predict(self,obs,mask):
        o=torch.tensor(obs[None,:]);m=torch.tensor(mask[None,:])
        with torch.no_grad():
            action,stats,_=self.actor.get_action_and_stats([o],masks=m)
            value=self.critic.critic_pass([o])[0]['extrinsic'].flatten().item()
        raw=action.continuous_tensor.flatten().tolist();discrete=int(action.discrete_tensor.flatten().item())
        env=stats['env_action'].continuous.flatten().tolist()
        return dict(rawContinuous=raw,continuous=env,discrete=discrete,
                    logProbability=float(stats['log_probs'].flatten().sum().item()),value=value)

    def _reward(self,parts,terminal=False):
        if not isinstance(parts,dict) or set(parts)!=REWARD_KEYS:raise ValueError('All five reward components are required')
        values={k:float(v) for k,v in parts.items()}
        if not all(math.isfinite(v) for v in values.values()):raise ValueError('Non-finite reward')
        if any(values[k]<0 for k in REWARD_KEYS-{'terminal'}):raise ValueError('This reward profile has nonnegative shaping only')
        if not terminal and values['terminal']!=0:raise ValueError('Terminal reward before completed outcome')
        return values

    def _close_transition(self,parts,next_value,done):
        if self.pending is None:raise ValueError('No action awaiting its transition')
        parts=self._reward(parts,done)
        row=dict(self.pending,rewards=parts,reward=sum(parts.values()),nextValue=next_value,terminal=done)
        with self.active['path'].open('a',encoding='utf8') as f:f.write(json.dumps(row,allow_nan=False)+'\n')
        self.active['count']+=1;self.log(dict(kind='transition',**row));self.pending=None

    def handle(self,msg):
        if self.poisoned:raise RuntimeError('Session quarantined after failed update; start a fresh reviewed session')
        kind=msg.get('kind')
        if kind=='begin':
            if self.active is not None:raise ValueError('A match is already active')
            mid=safe_id(msg['matchId'])
            if mid in self.seen:raise ValueError('Duplicate match identity')
            if msg.get('version')!=self.version:raise ValueError('Stale policy version')
            if msg.get('policyTransform')!='reflect-right-start-v1' or type(msg.get('reflected')) is not bool:raise ValueError('Explicit reflection provenance required')
            path=self.output/(mid+'-transitions.jsonl');path.touch(exist_ok=False)
            self.seen.add(mid);self.active={'id':mid,'path':path,'count':0,'weights':state_hash(self.actor),'reflected':msg['reflected']};self.pending=None
            self.log(dict(kind='begin',version=self.version,**{k:v for k,v in self.active.items() if k!='path'}))
            return {'state':'collecting','version':self.version}
        if self.active is None or msg.get('matchId')!=self.active['id']:raise ValueError('No matching active match')
        if kind=='decision':
            obs=finite(msg['observation'],39);mask=finite(msg['mask'],5)
            if not np.all(mask==1):raise ValueError('First experiment keeps all five actions unmasked')
            tick=msg['tick']
            if type(tick) is not int or tick<0:raise ValueError('Invalid physics tick')
            if self.pending is None and tick!=0:raise ValueError('The first decision must be tick zero')
            if self.pending is not None and tick!=self.pending['tick']+1:raise ValueError('Expected exactly one 50Hz decision per tick')
            applied=finite(msg.get('previousApplied',[]),3) if self.pending is not None else None
            self._reward(msg['rewards'])
            answer=self.predict(obs,mask)
            if self.pending is not None:self._close_transition(msg['rewards'],answer['value'],False)
            elif any(self._reward(msg['rewards']).values()):raise ValueError('Initial observation must not have preceding rewards')
            if applied is not None:self.log({'kind':'applied','matchId':msg['matchId'],'tick':tick-1,'continuous':applied.tolist()})
            self.pending=dict(matchId=msg['matchId'],version=self.version,tick=tick,observation=obs.tolist(),mask=mask.tolist(),**answer)
            self.log(dict(kind='action',**self.pending))
            return dict(version=self.version,tick=tick,**answer)
        if kind=='abort':
            self.log({'kind':'abort','matchId':self.active['id'],'reason':str(msg.get('reason','aborted'))})
            self.closed.add(self.active['id']);self.active=None;self.pending=None
            return {'state':'aborted','updated':False,'version':self.version}
        if kind=='finish':
            outcome=msg['outcome']
            if outcome not in ('AIWin','AILoss','DoubleKnockout'):raise ValueError('Unknown natural outcome; use abort for interruption')
            expected=-1. if outcome=='AILoss' else 1.
            parts=self._reward(msg['rewards'],True)
            if parts['terminal']!=expected:raise ValueError('Terminal reward contradicts outcome')
            self._close_transition(parts,0.,True)
            facing=approach=0.
            with self.active['path'].open(encoding='utf8') as f:
                for line in f:
                    components=json.loads(line)['rewards'];facing+=components['facing'];approach+=components['approach']
            if facing>.030001 or approach>.050001:
                self.poisoned=True;raise ValueError('Per-match shaping cap exceeded')
            if state_hash(self.actor)!=self.active['weights']:raise RuntimeError('Weights changed within a match')
            self.batch.append((self.active['path'],self.active['count']));self.closed.add(self.active['id']);self.active=None
            self.log({'kind':'finish','matchId':msg['matchId'],'outcome':outcome,'version':self.version})
            if outcome!='AILoss':return {'state':'recorded-no-update','updated':False,'version':self.version}
            count=sum(n for _,n in self.batch)
            if count<256:return {'state':'insufficient-data','updated':False,'version':self.version,'samples':count}
            if count>100000:
                # Preserve disk records; do not allocate an unbounded update batch.
                self.batch=[];self.log({'kind':'update-skipped','reason':'batch-too-large','samples':count,'version':self.version})
                return {'state':'batch-too-large','updated':False,'version':self.version,'samples':count}
            try:return self.update(msg['matchId'])
            except Exception:
                self.poisoned=True
                raise
        raise ValueError('Unknown protocol message')

    def tensors(self,rows):
        obs=torch.tensor([r['observation'] for r in rows]);masks=torch.tensor([r['mask'] for r in rows])
        actions=AgentAction(torch.tensor([r['rawContinuous'] for r in rows]),[torch.tensor([[r['discrete']] for r in rows])])
        return obs,masks,actions

    def update(self,trigger):
        # Called exclusively after an eligible completed loss, never on buffer fill.
        rows=[]
        for path,count in self.batch:
            with path.open(encoding='utf8') as f:part=[json.loads(line) for line in f]
            if len(part)!=count:raise ValueError('Transition spool changed')
            rows.extend(part)
        advantages,targets=gae_returns(rows)
        returns=torch.tensor(targets)
        advantages=torch.tensor((advantages-advantages.mean())/(advantages.std()+1e-8))
        obs,masks,actions=self.tensors(rows);old=torch.tensor([r['logProbability'] for r in rows]);old_values=torch.tensor([r['value'] for r in rows])
        with torch.no_grad():
            recomputed=self.actor.get_stats([obs],actions,masks=masks)['log_probs'].flatten().sum(1)
            if not torch.allclose(old,recomputed,atol=2e-5,rtol=2e-5):raise ValueError('Old action probabilities do not match current policy')
        before=state_hash(self.actor);original=copy.deepcopy((self.actor.state_dict(),self.critic.state_dict(),self.optim.state_dict()))
        metrics=[];next_version=self.version+1;target=self.output/f'version-{next_version:04d}'
        if target.exists():raise ValueError('Version already exists')
        tmp=Path(tempfile.mkdtemp(prefix='.pending-',dir=self.output))
        try:
            for idx in np.array_split(self.rng.permutation(len(rows)),math.ceil(len(rows)/128)):
                a=AgentAction(actions.continuous_tensor[idx],[actions.discrete_list[0][idx]])
                stats=self.actor.get_stats([obs[idx]],a,masks=masks[idx]);lp=stats['log_probs'].flatten().sum(1)
                ratio=(lp-old[idx]).exp();adv=advantages[idx]
                actor_loss=-torch.minimum(ratio*adv,torch.clamp(ratio,.9,1.1)*adv).mean()
                values=self.critic.critic_pass([obs[idx]])[0]['extrinsic'].flatten()
                value_loss=(values-returns[idx]).square().mean();entropy=stats['entropy'].mean()
                loss=actor_loss+.5*value_loss-.001*entropy
                if not torch.isfinite(loss):raise ValueError('Non-finite optimization loss')
                self.optim.zero_grad();loss.backward();torch.nn.utils.clip_grad_norm_(list(self.actor.parameters())+list(self.critic.parameters()),.5);self.optim.step()
                with torch.no_grad():
                    newlp=self.actor.get_stats([obs],actions,masks=masks)['log_probs'].flatten().sum(1)
                    logratio=newlp-old;kl=((logratio.exp()-1)-logratio).mean().item()
                if not math.isfinite(kl):raise ValueError('Non-finite policy divergence')
                metrics.append({'policyLoss':actor_loss.item(),'valueLoss':value_loss.item(),'entropy':entropy.item(),'kl':kl,'clipFraction':float(((ratio-1).abs()>.1).float().mean())})
                if kl>.01:break
            if not all(torch.isfinite(p).all() for p in list(self.actor.parameters())+list(self.critic.parameters())):raise ValueError('Non-finite weights')
            checkpoint={'Policy':self.actor.state_dict(),'Optimizer:critic':self.critic.state_dict(),'global_step':self.policy.global_step.state_dict(),'adaptationOptimizer':self.optim.state_dict(),'adaptationVersion':next_version}
            torch.save(checkpoint,tmp/'checkpoint.pt')
            ModelSerializer(self.policy).export_policy_model(str(tmp/'ArenaDuel'))
            import onnx
            graph=onnx.load(str(tmp/'ArenaDuel.onnx'));onnx.checker.check_model(graph)
            if graph.graph.input[0].type.tensor_type.shape.dim[1].dim_value!=39:raise ValueError('Export observation width mismatch')
            saved=torch.load(tmp/'checkpoint.pt',map_location='cpu')
            if not all(torch.equal(v,saved['Policy'][k]) for k,v in self.actor.state_dict().items()):raise ValueError('Checkpoint reload mismatch')
            report={'state':'updated','updated':True,'version':next_version,'triggerMatchId':trigger,'matchIds':sorted({r['matchId'] for r in rows}),'samples':len(rows),'minibatches':len(metrics),'metrics':metrics,'settings':self.settings,'actorBefore':before,'actorAfter':state_hash(self.actor),'checkpointSha256':sha(tmp/'checkpoint.pt'),'onnxSha256':sha(tmp/'ArenaDuel.onnx')}
            (tmp/'update.json').write_text(json.dumps(report,indent=2,allow_nan=False),encoding='utf8')
            # Publish immutable files first; only COMMITTED.json makes a version selectable.
            # This avoids moving an entire directory on Windows while an importer holds a file.
            target.mkdir()
            for name in ('checkpoint.pt','ArenaDuel.onnx','update.json'):
                shutil.copyfile(tmp/name,target/name)
            marker=target/'COMMITTED.pending'
            marker.write_text(json.dumps({'version':next_version,'checkpointSha256':sha(target/'checkpoint.pt'),'onnxSha256':sha(target/'ArenaDuel.onnx')},allow_nan=False),encoding='utf8')
            if sha(target/'checkpoint.pt')!=report['checkpointSha256'] or sha(target/'ArenaDuel.onnx')!=report['onnxSha256']:raise ValueError('Published version hash mismatch')
            os.replace(marker,target/'COMMITTED.json')
        except Exception:
            self.actor.load_state_dict(original[0]);self.critic.load_state_dict(original[1]);self.optim.load_state_dict(original[2]);self.poisoned=True
            raise
        self.version=next_version;self.batch=[];self.log(dict(kind='update',**report))
        if sha(self.source)!=self.source_before:raise RuntimeError('Original source changed')
        return report

def serve(engine,port,ready=None):
    with socket.socket() as server:
        server.bind(('127.0.0.1',port));server.listen(1);print(f'Adaptive test connection listening on 127.0.0.1:{port}',flush=True)
        if ready:ready(server.getsockname()[1])
        with server.accept()[0] as connection:
            connection.settimeout(None)  # Untimed fights and inter-round waits; owner closes the process.
            with connection.makefile('rwb') as stream:
                while True:
                    line=stream.readline(1000001)
                    if not line:break
                    try:
                        if len(line)>1000000:raise ValueError('Message too large')
                        answer={'ok':True,**engine.handle(json.loads(line))}
                    except Exception as exc:answer={'ok':False,'error':str(exc)}
                    stream.write((json.dumps(answer,allow_nan=False)+'\n').encode());stream.flush()
        if engine.active:engine.log({'kind':'disconnect','matchId':engine.active['id'],'updated':False})

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--checkpoint',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--port',type=int,default=5017);p.add_argument('--seed',type=int,default=7117);p.add_argument('--resume-from',type=Path);args=p.parse_args()
    serve(AdaptiveBridge(args.checkpoint,args.output,args.seed,args.resume_from),args.port)
