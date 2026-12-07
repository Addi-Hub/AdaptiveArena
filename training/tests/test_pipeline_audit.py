import importlib.util
import json
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from pipeline_audit import compare_transport
import run_self_play as bridge


class PipelineAuditTests(unittest.TestCase):
    def test_audit_config_preserves_terminal_episodes_between_team_changes(self):
        config = bridge.config_for(dict(algorithm='PPO', mode='self-play-damage-rewards', trainingProfile='pipeline-audit-v1',
            parallelArenas=4, targetSteps=50000, batchSize=128, bufferSize=1024, hiddenUnits=64,
            layers=2, seed=4107, startDistribution='uniform-angle-v1',learningRate=.0003,
            damageDealtReward=.003, damageTakenReward=-.003))
        b=config['behaviors']['ArenaDuel']
        self.assertEqual(b['max_steps'],50000)
        self.assertGreater(b['self_play']['team_change']/4,15/.02)
        self.assertGreaterEqual(b['max_steps']/b['self_play']['team_change'],4)

    def test_comparison_detects_transport_and_reward_corruption(self):
        with tempfile.TemporaryDirectory() as temp:
            p=Path(temp)
            obs=dict(team=0,agentId=3,terminal=True,reward=-.955,obs=[0.]*35)
            action=dict(team=0,agentId=3,continuous=[.1,.2,.3,.4],discrete=[1])
            unity=[dict(obs,kind='observation'),dict(action,kind='action'),dict(team=0,agentId=3,kind='reward',source='hit',reward=.045)]
            received=[dict(obs,kind='received',message=0),dict(obs,kind='converted',message=0),dict(action,kind='sent-action')]
            write=lambda file,rows:(p/file).write_text(''.join(json.dumps(r)+'\n' for r in rows))
            write('unity.jsonl',unity);write('python.jsonl',received);(p/'unity-finished.json').write_text('{}')
            self.assertTrue(all(compare_transport(p)['checks'].values()))
            received[0]['reward']=-1.
            write('python.jsonl',received)
            result=compare_transport(p)
            self.assertFalse(result['checks']['observations_and_rewards_match'])
            self.assertFalse(result['checks']['protobuf_conversion_matches'])
            received[0]['reward']=obs['reward'];received[2]['continuous'][0]=-.9
            write('python.jsonl',received)
            self.assertFalse(compare_transport(p)['checks']['actions_match'])

    def test_only_verified_reset_and_disconnected_noops_are_excluded(self):
        with tempfile.TemporaryDirectory() as temp:
            p=Path(temp)
            obs=dict(kind='observation',team=0,agentId=3,terminal=True,reward=-1.,obs=[0.]*35,communicatorOn=True)
            first=dict(kind='action',team=0,agentId=3,continuous=[.1,.2,.3,.4],discrete=[1],tick=7,epoch=1,communicatorOn=True)
            reset=dict(first,continuous=[0.]*4,discrete=[0],tick=0,epoch=2)
            last=dict(first,tick=1,epoch=2)
            disconnected=dict(reset,communicatorOn=False,tick=2)
            unity=[obs,first,reset,last,disconnected]
            python=[dict(obs,kind='received',message=0),dict(obs,kind='converted',message=0),dict(first,kind='sent-action'),dict(last,kind='sent-action'),dict(kind='reset-command')]
            def write():
                (p/'unity.jsonl').write_text(''.join(json.dumps(r)+'\n' for r in unity))
                (p/'python.jsonl').write_text(''.join(json.dumps(r)+'\n' for r in python))
            write()
            report=compare_transport(p)
            self.assertTrue(report['checks']['actions_match'])
            self.assertEqual(report['transport']['resetNoOpActions'],1)
            self.assertEqual(report['transport']['excludedDisconnectedSamples'],1)
            reset['epoch']=1
            write()
            self.assertFalse(compare_transport(p)['checks']['actions_match'])
            reset['epoch']=2
            disconnected['communicatorOn']=True;disconnected['transportClosing']=True
            python.append(dict(kind='close-command'))
            write()
            self.assertTrue(compare_transport(p)['checks']['actions_match'])
            self.assertTrue(compare_transport(p)['checks']['lifecycle_boundaries_verified'])
            python.pop();write()
            self.assertFalse(compare_transport(p)['checks']['lifecycle_boundaries_verified'])
            python.append(dict(kind='close-command'))
            disconnected['reward']=.1
            write()
            self.assertFalse(compare_transport(p)['checks']['lifecycle_boundaries_verified'])

    def test_empty_traces_cannot_pass(self):
        with tempfile.TemporaryDirectory() as temp:
            checks=compare_transport(Path(temp))['checks']
            self.assertFalse(checks['observations_and_rewards_match'])
            self.assertFalse(checks['actions_match'])
            self.assertFalse(checks['terminal_samples_received'])

if __name__=='__main__':unittest.main()
