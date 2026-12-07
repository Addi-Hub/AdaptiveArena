"""Synthetic software fixtures only. These are not human matches or strength evidence."""
import copy,json,os,socket,sys,tempfile,threading,unittest
from pathlib import Path
from unittest.mock import patch
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import numpy as np
import torch
from adaptive_bridge import AdaptiveBridge,state_hash,sha,serve,gae_returns

SOURCE=Path(os.environ['ARENA_ADAPTATION_SOURCE'])
def rewards(terminal=0):return dict(damage=0.,dodge=0.,facing=0.,approach=0.,terminal=terminal)

class BridgeTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.root=Path(self.tmp.name)
        self.engine=AdaptiveBridge(SOURCE,self.root/'session');self.before=sha(SOURCE)
    def tearDown(self):
        self.assertEqual(self.before,sha(SOURCE));self.tmp.cleanup()
    def begin(self,name='fixture'):
        return self.engine.handle(dict(kind='begin',matchId=name,version=self.engine.version,policyTransform='reflect-right-start-v1',reflected=True))
    def decision(self,tick,name='fixture'):
        return self.engine.handle(dict(kind='decision',matchId=name,tick=tick,observation=[.01]*39,mask=[1.]*5,rewards=rewards(),previousApplied=[0.,0.,0.]))
    def finish(self,outcome,name='fixture'):
        return self.engine.handle(dict(kind='finish',matchId=name,outcome=outcome,rewards=rewards(-1 if outcome=='AILoss' else 1)))
    def test_collection_exact_log_probs_and_raw_to_env_scaling(self):
        h=state_hash(self.engine.actor);critic=state_hash(self.engine.critic);self.begin();a=self.decision(0)
        np.testing.assert_allclose(a['continuous'],np.clip(a['rawContinuous'],-3,3)/3,atol=1e-7)
        o,m,acts=self.engine.tensors([self.engine.pending])
        lp=self.engine.actor.get_stats([o],acts,masks=m)['log_probs'].flatten().sum().item()
        self.assertAlmostEqual(lp,a['logProbability'],places=5)
        self.assertEqual(h,state_hash(self.engine.actor));self.finish('AIWin');self.assertEqual(h,state_hash(self.engine.actor));self.assertEqual(0,self.engine.version)
        self.assertEqual(critic,state_hash(self.engine.critic))
    def test_terminal_bootstrap_and_no_return_leak_between_matches(self):
        rows=[dict(reward=.1,value=.5,nextValue=.25,terminal=False),dict(reward=-1.,value=.25,nextValue=123.,terminal=True),dict(reward=1.,value=0.,nextValue=0.,terminal=True)]
        adv,targets=gae_returns(rows)
        self.assertAlmostEqual(float(adv[1]),-1.25,places=6)
        self.assertAlmostEqual(float(adv[0]),.1+.999*.25-.5+.999*.95*(-1.25),places=6)
        self.assertAlmostEqual(float(targets[2]),1.,places=6)
    def test_abort_doubleko_insufficient_and_duplicate_gates(self):
        self.begin();self.decision(0);self.assertFalse(self.finish('DoubleKnockout')['updated'])
        with self.assertRaises(ValueError):self.begin()
        self.begin('short');self.decision(0,'short');self.assertEqual('insufficient-data',self.finish('AILoss','short')['state'])
        self.begin('abort');self.decision(0,'abort');self.assertFalse(self.engine.handle(dict(kind='abort',matchId='abort'))['updated'])
        self.assertEqual(0,self.engine.version)
    def test_invalid_observation_and_order_rejected(self):
        self.begin();self.decision(0)
        with self.assertRaises(ValueError):self.decision(2)
        with self.assertRaises(ValueError):self.engine.handle(dict(kind='decision',matchId='fixture',tick=1,observation=[float('nan')]*39,mask=[1]*5,rewards=rewards()))
        with self.assertRaises(ValueError):self.engine.handle(dict(kind='finish',matchId='fixture',outcome='AILoss',rewards=rewards(1)))
    def test_only_completed_loss_updates_once_and_exports(self):
        normalization={k:v.clone() for k,v in self.engine.actor.state_dict().items() if 'normalizer' in k}
        self.begin('win')
        for i in range(128):self.decision(i,'win')
        self.finish('AIWin','win');h=state_hash(self.engine.actor)
        self.begin('loss')
        for i in range(128):self.decision(i,'loss')
        self.assertEqual(h,state_hash(self.engine.actor))
        r=self.finish('AILoss','loss');self.assertTrue(r['updated']);self.assertEqual(256,r['samples']);self.assertEqual(['loss','win'],r['matchIds'])
        self.assertNotEqual(h,state_hash(self.engine.actor));self.assertTrue((self.root/'session/version-0001/ArenaDuel.onnx').exists())
        with self.assertRaises(ValueError):self.finish('AILoss','loss')
        self.assertEqual(1,self.engine.version);self.assertEqual([],self.engine.batch)
        self.assertTrue(all(torch.equal(v,self.engine.actor.state_dict()[k]) for k,v in normalization.items()))
    def test_export_failure_rolls_back_and_quarantines(self):
        self.begin()
        for i in range(256):self.decision(i)
        h=state_hash(self.engine.actor)
        with patch('adaptive_bridge.ModelSerializer.export_policy_model',side_effect=OSError('fixture export failure')):
            with self.assertRaises(OSError):self.finish('AILoss')
        self.assertEqual(h,state_hash(self.engine.actor));self.assertEqual(0,self.engine.version);self.assertFalse((self.root/'session/version-0001').exists());self.assertTrue(self.engine.poisoned)
    def test_resume_restores_actor_critic_optimizer_and_updates_next_version(self):
        self.begin()
        for i in range(256):self.decision(i)
        self.finish('AILoss')
        parent=self.root/'session/version-0001';before=sha(parent/'checkpoint.pt')
        original=self.engine
        resumed=AdaptiveBridge(SOURCE,self.root/'continued',seed=7118,resume_from=parent)
        self.assertEqual(1,resumed.version);self.assertEqual([],resumed.batch)
        self.assertEqual(state_hash(original.actor),state_hash(resumed.actor))
        self.assertEqual(state_hash(original.critic),state_hash(resumed.critic))
        self.assertEqual(original.optim.state_dict()['param_groups'],resumed.optim.state_dict()['param_groups'])
        for key,value in original.optim.state_dict()['state'].items():
            for k,v in value.items():torch.testing.assert_close(v,resumed.optim.state_dict()['state'][key][k],rtol=0,atol=0)
        self.engine=resumed;self.begin('continued')
        for i in range(256):self.decision(i,'continued')
        reply=self.finish('AILoss','continued')
        self.assertEqual(2,reply['version']);self.assertTrue((self.root/'continued/version-0002/COMMITTED.json').exists())
        self.assertEqual(before,sha(parent/'checkpoint.pt'))
    def test_resume_rejects_missing_commit_and_tampered_checkpoint(self):
        self.begin()
        for i in range(256):self.decision(i)
        self.finish('AILoss');parent=self.root/'session/version-0001'
        marker=parent/'COMMITTED.json';data=marker.read_bytes();marker.unlink()
        with self.assertRaises(FileNotFoundError):AdaptiveBridge(SOURCE,self.root/'bad1',resume_from=parent)
        marker.write_bytes(data)
        with (parent/'checkpoint.pt').open('ab') as f:f.write(b'tampered')
        with self.assertRaisesRegex(ValueError,'hash mismatch'):AdaptiveBridge(SOURCE,self.root/'bad2',resume_from=parent)
        self.assertFalse((self.root/'bad2/rollouts.jsonl').exists())
    def test_real_loopback_protocol(self):
        ready=threading.Event();ports=[]
        def listening(port):ports.append(port);ready.set()
        thread=threading.Thread(target=serve,args=(self.engine,0,listening));thread.start();self.assertTrue(ready.wait(2))
        with socket.create_connection(('127.0.0.1',ports[0]),timeout=5) as c:
            with c.makefile('rwb') as f:
                f.write((json.dumps(dict(kind='begin',matchId='socket',version=0,policyTransform='reflect-right-start-v1',reflected=False))+'\n').encode());f.flush()
                self.assertEqual('collecting',json.loads(f.readline())['state'])
                f.write((json.dumps(dict(kind='abort',matchId='socket'))+'\n').encode());f.flush();self.assertFalse(json.loads(f.readline())['updated'])
        thread.join(5);self.assertFalse(thread.is_alive())

if __name__=='__main__':unittest.main()
