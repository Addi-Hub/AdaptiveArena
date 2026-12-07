import json,tempfile,unittest
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from audit_human_matches import audit_match,EXPECTED_SHA

class HumanAuditTests(unittest.TestCase):
    def fixture(self,root):
        state=lambda hp:{'x':0.,'y':0.,'hp':hp,'healCharges':2}
        stats=lambda:{'lightAttacks':0,'heavyAttacks':0,'hits':0,'damageDealt':0,'damageTaken':0,'hpHealed':0,'dodges':0,'attacksDodged':0,'healsStarted':0,'healsCancelled':0,'attacksCancelled':0}
        m={'matchId':'fixture','status':'completed','outcome':'PlayerWin','seconds':.02,'fixedDeltaTime':.02,'humanHp':100,'opponentHp':0,'humanWin':True,'opponentWin':False,'context':'human-vs-frozen-policy','policySha256':EXPECTED_SHA,'policyTransform':'reflect-right-start-v1','human':stats(),'bot':stats()}
        m['human'].update(lightAttacks=1,hits=1,damageDealt=100);m['bot']['damageTaken']=100
        frames=[{'matchId':'fixture','tick':0,'seconds':0.,'human':state(100),'bot':state(100)}, {'matchId':'fixture','tick':1,'seconds':.02,'human':state(100),'bot':state(0)}]
        events=[{'matchId':'fixture','seconds':0.,'fighter':'human','action':'light','amount':0},{'matchId':'fixture','seconds':.02,'fighter':'human','action':'hit','amount':100},{'matchId':'fixture','seconds':.02,'fighter':'bot','action':'damage','amount':100}]
        for name,rows in [('states',frames),('events',events)]:
            (root/f'fixture-{name}.jsonl').write_text(''.join(json.dumps(r)+'\n' for r in rows),encoding='utf8')
        return {'id':'fixture-run','policySha256':EXPECTED_SHA},m

    def test_completed_loss_is_trigger_but_never_ppo_ready(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);s,m=self.fixture(root);r=audit_match(root,s,m)
            self.assertTrue(r['telemetryConsistent']);self.assertTrue(r['lossTriggerEligible']);self.assertFalse(r['ppoReady'])

    def test_restart_cannot_trigger_update(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);s,m=self.fixture(root);m.update(status='aborted',outcome='Restarted',humanWin=False)
            self.assertFalse(audit_match(root,s,m)['lossTriggerEligible'])

    def test_double_knockout_cannot_trigger_update(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);s,m=self.fixture(root);m.update(outcome='DoubleKnockout',opponentWin=True)
            self.assertFalse(audit_match(root,s,m)['lossTriggerEligible'])

    def test_corrupt_event_totals_rejected(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);s,m=self.fixture(root);m['human']['hits']=2
            r=audit_match(root,s,m);self.assertFalse(r['telemetryConsistent']);self.assertFalse(r['lossTriggerEligible'])

    def test_wrong_checkpoint_rejected(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);s,m=self.fixture(root);m['policySha256']='wrong'
            self.assertFalse(audit_match(root,s,m)['lossTriggerEligible'])

    def test_missing_stream_rejected(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);s,m=self.fixture(root);(root/'fixture-events.jsonl').unlink()
            self.assertFalse(audit_match(root,s,m)['lossTriggerEligible'])

if __name__=='__main__':unittest.main()
