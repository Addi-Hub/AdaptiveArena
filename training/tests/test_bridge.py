"""Bridge checks; the optional toy training test is not an arena performance test."""
import importlib.util
import json
from pathlib import Path
import sys
import tempfile
import unittest

SCRIPT = Path(__file__).resolve().parents[1] / 'run_self_play.py'
spec = importlib.util.spec_from_file_location('bridge', SCRIPT)
bridge = importlib.util.module_from_spec(spec)
spec.loader.exec_module(bridge)


def settings():
    return dict(algorithm='PPO', parallelArenas=1, batchSize=128, bufferSize=1024,
                learningRate=.0003, hiddenUnits=64, layers=2, targetSteps=10000, seed=4107)


def overnight_settings():
    return dict(algorithm='PPO', mode='self-play-damage-rewards', trainingProfile='overnight-ppo-v1',
                parallelArenas=16, targetSteps=20000000, batchSize=1024, bufferSize=20480,
                hiddenUnits=256, layers=2, seed=4107, startDistribution='uniform-angle-v1',
                learningRate=.0002, trainingEpisodeSeconds=30, winReward=1., lossReward=-1.,
                timeoutReward=-1., damageDealtReward=.003, damageTakenReward=-.003)


class BridgeTests(unittest.TestCase):
    def test_isolated_cue_resume_preserves_state_and_relocates_pruning(self):
        base={**overnight_settings(),'targetSteps':500000,'seed':4113,'aimControl':'turn-rate-v1',
              'facingOnlyNear':True,'approachReward':.01,'damageTakenReward':0.,'timeoutReward':-.1,
              'dodgeReward':.02,'facingReward':.001,'observationFrame':'world-v1'}
        for schema,parent_profile,child_profile in [('combat-v1','quick-ppo-cue-control-v1','quick-ppo-cue-extended-v1'),('attack-cues-v2','quick-ppo-cue-treatment-v2','quick-ppo-cue-extended-v2'),('attack-cues-v2','quick-ppo-cue-extended-v2','quick-ppo-cue-5m-v2')]:
            parent_settings={**base,'observationSchema':schema,'trainingProfile':parent_profile}
            if child_profile=='quick-ppo-cue-5m-v2':parent_settings.update(targetSteps=2000000,resumeFromRunId='grandparent')
            target=5000000 if child_profile=='quick-ppo-cue-5m-v2' else 2000000
            child_settings={**parent_settings,'targetSteps':target,'trainingProfile':child_profile,'resumeFromRunId':'parent'}
            cfg=bridge.config_for(child_settings)
            expected=bridge.config_for(parent_settings);expected['behaviors']['ArenaDuel']['max_steps']=target
            self.assertEqual(cfg,expected)
            with tempfile.TemporaryDirectory() as temp:
                parent=Path(temp)/'parent';child=Path(temp)/'child';child.mkdir()
                original=parent/'trainer/checkpoint';pt=original/'ArenaDuel/checkpoint.pt';pt.parent.mkdir(parents=True)
                pt.write_bytes(b'optimizer-normalization-weights-global-step')
                (parent/'settings.json').write_text(json.dumps(parent_settings))
                (parent/'training-status.json').write_text(json.dumps({'state':'completed','steps':parent_settings['targetSteps']}))
                logs=original/'run_logs';logs.mkdir()
                (logs/'training_status.json').write_text(json.dumps({'ArenaDuel':{'checkpoints':[{'file_path':str(pt),'auxillary_file_paths':[str(pt)]}],'elo':1200}}))
                bridge.prepare_resume(child,child_settings,cfg)
                copied=child/'trainer/checkpoint/ArenaDuel/checkpoint.pt'
                self.assertEqual(copied.read_bytes(),pt.read_bytes())
                manager=json.loads((child/'trainer/checkpoint/run_logs/training_status.json').read_text())
                self.assertEqual(manager['ArenaDuel']['checkpoints'][0]['file_path'],str(copied))
                self.assertEqual(json.loads((child/'resume.json').read_text())['resetTrainerSteps'],False)
                with self.assertRaises(ValueError):bridge.prepare_resume(child,child_settings,cfg)
            for change in [{'observationSchema':'bad'},{'resumeFromRunId':''},{'targetSteps':1500000},{'damageTakenReward':-.003}]:
                with self.assertRaises(ValueError):bridge.config_for({**child_settings,**change})

    def test_attack_cue_screen_matches_and_rejects_schema_drift(self):
        base={**overnight_settings(),'targetSteps':500000,'seed':4113,'aimControl':'turn-rate-v1',
              'facingOnlyNear':True,'approachReward':.01,'damageTakenReward':0.,'timeoutReward':-.1,
              'dodgeReward':.02,'facingReward':.001}
        control={**base,'trainingProfile':'quick-ppo-cue-control-v1','observationSchema':'combat-v1'}
        treatment={**base,'trainingProfile':'quick-ppo-cue-treatment-v2','observationSchema':'attack-cues-v2'}
        self.assertEqual(bridge.config_for(control),bridge.config_for(treatment))
        for update in [{'seed':4112},{'observationSchema':'combat-v1'},{'initializeFromRunId':'parent'},
                       {'targetSteps':250000},{'damageTakenReward':-.003},{'startDistribution':'close-angle-v1'}]:
            with self.assertRaises(ValueError):bridge.config_for({**treatment,**update})
        with self.assertRaises(ValueError):bridge.config_for({**overnight_settings(),'observationSchema':'attack-cues-v2'})

    def test_initialization_rejects_cross_schema_before_copying_weights(self):
        with tempfile.TemporaryDirectory() as temp:
            parent=Path(temp)/'parent';child=Path(temp)/'child'
            parent.mkdir();child.mkdir()
            (parent/'settings.json').write_text(json.dumps({'aimControl':'turn-rate-v1','observationSchema':'combat-v1'}))
            (parent/'training-status.json').write_text(json.dumps({'state':'completed'}))
            with self.assertRaisesRegex(ValueError,'observation schemas'):
                bridge.freeze_initialization(child,{'initializeFromRunId':'parent','observationSchema':'attack-cues-v2'}, {})
            self.assertFalse((child/'initial-policy.pt').exists())

    def test_dodge_audit_keeps_rewards_and_history(self):
        base={**overnight_settings(),'targetSteps':100000,'seed':4112,'aimControl':'turn-rate-v1',
              'facingOnlyNear':True,'approachReward':.01,'damageTakenReward':0.,'timeoutReward':-.1,
              'dodgeReward':.02,'facingReward':.001,'initializeFromRunId':'parent',
              'initializeFromCheckpoint':'ArenaDuel-149630.pt','trainingProfile':'quick-ppo-dodge-audit-v1'}
        c=bridge.config_for(base)['behaviors']['ArenaDuel']
        self.assertEqual(c['max_steps'],100000);self.assertEqual(c['self_play']['window'],10)
        self.assertEqual(c['self_play']['save_steps'],50000)
        for update in [{'seed':4111},{'approachTargetFraction':.7},{'damageTakenReward':-.003},{'targetSteps':250000}]:
            with self.assertRaises(ValueError):bridge.config_for({**base,**update})

    def test_depth_screen_changes_only_guidance_target_and_rejects_drift(self):
        base={**overnight_settings(),'targetSteps':250000,'seed':4111,'aimControl':'turn-rate-v1',
              'facingOnlyNear':True,'approachReward':.01,'damageTakenReward':0.,'timeoutReward':-.1,
              'dodgeReward':.02,'facingReward':.001,'initializeFromRunId':'parent',
              'initializeFromCheckpoint':'ArenaDuel-149630.pt'}
        control={**base,'trainingProfile':'quick-ppo-depth-control-v1','approachTargetFraction':1.}
        treatment={**base,'trainingProfile':'quick-ppo-depth-treatment-v1','approachTargetFraction':.7}
        self.assertEqual(bridge.config_for(control),bridge.config_for(treatment))
        for update in [{'seed':4110},{'approachTargetFraction':1.},{'approachReward':.02},
                       {'initializeFromRunId':''},{'rangeOnlyMissPenalty':True}]:
            with self.assertRaises(ValueError):bridge.config_for({**treatment,**update})

    def test_range_screen_changes_only_reward_and_rejects_drift(self):
        base={**overnight_settings(),'targetSteps':250000,'seed':4110,'aimControl':'turn-rate-v1',
              'facingOnlyNear':True,'approachReward':.01,'damageTakenReward':0.,'timeoutReward':-.1,
              'dodgeReward':.02,'facingReward':.001,'initializeFromRunId':'parent',
              'initializeFromCheckpoint':'ArenaDuel-149630.pt','rangeOnlyMissPenalty':True}
        control={**base,'trainingProfile':'quick-ppo-range-control-v1'}
        treatment={**base,'trainingProfile':'quick-ppo-range-penalty-v1','missedSwingReward':-.01}
        self.assertEqual(bridge.config_for(control),bridge.config_for(treatment))
        for update in [{'seed':4109},{'rangeOnlyMissPenalty':False},{'missedSwingReward':-.02},
                       {'initializeFromRunId':''},{'initializeFromCheckpoint':'checkpoint.pt'},
                       {'observationFrame':'opponent-v1'},{'targetSteps':500000}]:
            with self.assertRaises(ValueError):bridge.config_for({**treatment,**update})
        with self.assertRaises(ValueError):bridge.config_for({**overnight_settings(),'rangeOnlyMissPenalty':True})

    def test_frame_screen_configs_are_identical_and_reject_cross_frame_weights(self):
        base={**overnight_settings(), 'targetSteps':500000,'seed':4109,'startDistribution':'close-angle-v1',
              'aimControl':'turn-rate-v1','facingOnlyNear':True,'approachReward':.01,
              'damageTakenReward':0.,'timeoutReward':-.1,'dodgeReward':.02,'facingReward':.001}
        world={**base,'trainingProfile':'quick-ppo-frame-world-v1','observationFrame':'world-v1'}
        relative={**base,'trainingProfile':'quick-ppo-frame-opponent-v1','observationFrame':'opponent-v1'}
        self.assertEqual(bridge.config_for(world),bridge.config_for(relative))
        for update in [{'observationFrame':'world-v1'},{'observationFrame':'bad'}, {'seed':4107},
                       {'initializeFromRunId':'old'}, {'targetSteps':250000}, {'damageDealtReward':.004}]:
            with self.assertRaises(ValueError):bridge.config_for({**relative,**update})
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp);source=root/'source';source.mkdir();run=root/'child';run.mkdir()
            (source/'settings.json').write_text(json.dumps({**world,'hiddenUnits':256,'layers':2}))
            (source/'training-status.json').write_text(json.dumps({'state':'completed'}))
            with self.assertRaisesRegex(ValueError,'frame mismatch'):
                bridge.freeze_initialization(run,{**relative,'initializeFromRunId':'source'}, {})

    def test_configuration_loads_in_pinned_trainer(self):
        from mlagents.trainers.learn import parse_command_line
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / 'config.yaml'
            path.write_text(json.dumps(bridge.config_for(settings())))
            previous = sys.argv
            try:
                sys.argv = ['mlagents-learn', str(path), '--run-id=fixture', '--results-dir=' + temp]
                options = parse_command_line()
                behavior = options.behaviors['ArenaDuel']
                self.assertEqual(behavior.max_steps, 10000)
                self.assertIsNotNone(behavior.self_play)
                self.assertEqual(options.env_settings.max_lifetime_restarts, 0)
            finally:
                sys.argv = previous

    def test_unsupported_smoke_settings_fail(self):
        for update in ({'parallelArenas': 500}, {'parallelArenas': 0}, {'parallelArenas': 2},
                       {'mode': 'self-play-smoke', 'parallelArenas': 4}, {'algorithm': 'SAC'}, {'facingReward': .01}):
            with self.assertRaises(ValueError):
                bridge.config_for({**settings(), **update})

    def test_baseline_preserves_smoke_learning_configuration(self):
        smoke = bridge.config_for(settings())['behaviors']['ArenaDuel']
        baseline = bridge.config_for({**settings(), 'mode': 'self-play-terminal-baseline',
                                      'targetSteps': 500000})['behaviors']['ArenaDuel']
        self.assertEqual(baseline['max_steps'], 500000)
        self.assertEqual(baseline['checkpoint_interval'], 50000)
        self.assertEqual(baseline['summary_freq'], 5000)
        for key in ('hyperparameters', 'network_settings', 'reward_signals', 'self_play', 'time_horizon'):
            self.assertEqual(smoke[key], baseline[key])

    def test_angle_experiment_preserves_reference_trainer_configuration(self):
        reference = {**settings(), 'mode': 'self-play-terminal-baseline', 'targetSteps': 500000}
        self.assertEqual(bridge.config_for(reference), bridge.config_for({**reference,
            'mode': 'self-play-varied-angles', 'startDistribution': 'uniform-angle-v1'}))

    def test_damage_experiment_only_changes_game_rewards(self):
        reference = {**settings(), 'mode': 'self-play-varied-angles', 'targetSteps': 500000}
        damage = {**reference, 'mode': 'self-play-damage-rewards',
                  'damageDealtReward': .003, 'damageTakenReward': -.003}
        self.assertEqual(bridge.config_for(reference), bridge.config_for(damage))
        for change in ({'damageDealtReward': 1}, {'damageTakenReward': .003}, {'healedReward': .01}):
            with self.assertRaises(ValueError):
                bridge.config_for({**damage, **change})

    def test_long_damage_run_retains_intermediate_checkpoints(self):
        short = {**settings(), 'mode': 'self-play-damage-rewards', 'parallelArenas': 16,
                 'damageDealtReward': .003, 'damageTakenReward': -.003, 'targetSteps': 500000}
        reference = bridge.config_for(short)['behaviors']['ArenaDuel']
        long = bridge.config_for({**short, 'targetSteps': 2000000})['behaviors']['ArenaDuel']
        self.assertEqual(long['max_steps'], 2000000)
        self.assertEqual(long['checkpoint_interval'], 50000)
        self.assertGreaterEqual(long['keep_checkpoints'], 40)
        for key in ('hyperparameters', 'network_settings', 'reward_signals', 'self_play', 'time_horizon', 'summary_freq'):
            self.assertEqual(long[key], reference[key])

    def test_larger_batch_changes_only_update_sizes(self):
        reference = {**settings(), 'mode': 'self-play-damage-rewards', 'parallelArenas': 16,
                     'damageDealtReward': .003, 'damageTakenReward': -.003, 'targetSteps': 2000000}
        small = bridge.config_for(reference)
        large = bridge.config_for({**reference, 'batchSize': 512, 'bufferSize': 8192})
        hp = large['behaviors']['ArenaDuel']['hyperparameters']
        self.assertEqual(hp['batch_size'], 512)
        self.assertEqual(hp['buffer_size'], 8192)
        hp['batch_size'] = 128
        hp['buffer_size'] = 1024
        self.assertEqual(large, small)

    def test_parallel_arenas_keep_total_budget_and_learning_parameters(self):
        reference = bridge.config_for({**settings(), 'mode': 'self-play-throughput', 'targetSteps': 100000})
        for count in (1, 4, 8, 16):
            with self.subTest(arenas=count):
                config = bridge.config_for({**settings(), 'mode': 'self-play-throughput',
                                           'targetSteps': 100000, 'parallelArenas': count})
                self.assertEqual(config['env_settings']['num_envs'], 1)
                self.assertEqual(config['env_settings']['num_areas'], count)
                behavior = config['behaviors']['ArenaDuel']
                self.assertEqual(behavior['max_steps'], 100000)
                self.assertEqual(behavior['self_play']['team_change'], 4000 * count)
                for key in ('hyperparameters', 'network_settings', 'reward_signals', 'time_horizon'):
                    self.assertEqual(behavior[key], reference['behaviors']['ArenaDuel'][key])

    def test_overnight_configuration_loads_with_pinned_trainer(self):
        from mlagents.trainers.learn import parse_command_line
        config = bridge.config_for(overnight_settings())
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / 'config.yaml'
            path.write_text(json.dumps(config))
            previous = sys.argv
            try:
                sys.argv = ['mlagents-learn', str(path), '--run-id=fixture', '--results-dir=' + temp]
                options = parse_command_line()
                b = options.behaviors['ArenaDuel']
                self.assertEqual(b.max_steps, 20000000)
                self.assertEqual(b.hyperparameters.batch_size, 1024)
                self.assertEqual(b.hyperparameters.buffer_size, 20480)
                self.assertEqual(b.time_horizon, 512)
                self.assertEqual(b.keep_checkpoints, 21)
                self.assertEqual(b.reward_signals[next(iter(b.reward_signals))].gamma, .999)
                self.assertEqual(b.self_play.window, 10)
                self.assertEqual(b.self_play.team_change, 200000)
                self.assertEqual(options.torch_settings.device, 'cpu')
            finally:
                sys.argv = previous
        self.assertEqual(config['behaviors']['ArenaDuel']['checkpoint_interval'], 1000000)
        for update in ({'targetSteps': 2000000}, {'parallelArenas': 1}, {'healedReward': .1},
                       {'startDistribution': 'horizontal-v1'}, {'trainingEpisodeSeconds': 15},
                       {'trainingProfile': 'unrecognized'}):
            with self.assertRaises(ValueError):
                bridge.config_for({**overnight_settings(), **update})

    def test_no_taken_penalty_keeps_the_same_trainer_configuration(self):
        control = {**overnight_settings(), 'targetSteps': 500000, 'trainingProfile': 'quick-ppo-control-v1'}
        proposal = {**control, 'trainingProfile': 'quick-ppo-no-damage-taken-v1', 'damageTakenReward': 0.}
        self.assertEqual(bridge.config_for(control), bridge.config_for(proposal))
        behavior = bridge.config_for(proposal)['behaviors']['ArenaDuel']
        self.assertEqual(behavior['max_steps'], 500000)
        self.assertEqual(behavior['checkpoint_interval'], 125000)
        self.assertEqual(behavior['keep_checkpoints'], 5)
        for change in ({'damageTakenReward': -.003}, {'damageTakenReward': .003},
                       {'damageDealtReward': 0}, {'timeoutReward': 0}, {'facingReward': .01}):
            with self.assertRaises(ValueError):
                bridge.config_for({**proposal, **change})

    def test_damage_scale_changes_rewards_only_not_ppo_configuration(self):
        control = {**overnight_settings(), 'targetSteps': 500000, 'trainingProfile': 'quick-ppo-control-v1'}
        treatment = {**control, 'trainingProfile': 'quick-ppo-damage-scale10-v1',
                     'damageDealtReward': .03, 'damageTakenReward': -.03}
        self.assertEqual(bridge.config_for(control), bridge.config_for(treatment))
        for change in ({'damageTakenReward': -.003}, {'damageDealtReward': .003},
                       {'timeoutReward': 0}, {'targetSteps': 20000000}, {'healedReward': .01}):
            with self.assertRaises(ValueError):
                bridge.config_for({**treatment, **change})

    def test_combined_reward_profile_keeps_quick_ppo_and_checks_coefficients(self):
        control = {**overnight_settings(), 'targetSteps': 500000, 'trainingProfile': 'quick-ppo-control-v1'}
        combined = {**control, 'trainingProfile': 'quick-ppo-combined-rewards-v1',
                    'damageTakenReward': 0., 'timeoutReward': -.1, 'dodgeReward': .02, 'facingReward': .001}
        self.assertEqual(bridge.config_for(control), bridge.config_for(combined))
        for change in ({'timeoutReward': -1.}, {'dodgeReward': 1.}, {'facingReward': .01},
                       {'damageTakenReward': -.003}, {'healedReward': .01}):
            with self.assertRaises(ValueError):
                bridge.config_for({**combined, **change})

    def test_miss_penalty_changes_only_reward_not_ppo_configuration(self):
        combined={**overnight_settings(), 'targetSteps':500000, 'trainingProfile':'quick-ppo-combined-rewards-v1',
                  'damageTakenReward':0., 'timeoutReward':-.1, 'dodgeReward':.02, 'facingReward':.001}
        treatment={**combined, 'trainingProfile':'quick-ppo-miss-penalty-v1', 'missedSwingReward':-.005}
        self.assertEqual(bridge.config_for(combined),bridge.config_for(treatment))
        for change in ({'missedSwingReward':0.}, {'missedSwingReward':.005}, {'dodgeReward':0.}, {'timeoutReward':-1.}):
            with self.assertRaises(ValueError):bridge.config_for({**treatment,**change})
        with self.assertRaises(ValueError):bridge.config_for({**combined,'missedSwingReward':-.005})

    def test_turn_close_profile_is_explicit_and_uses_same_ppo(self):
        base={**overnight_settings(),'targetSteps':500000,'trainingProfile':'quick-ppo-combined-rewards-v1',
              'damageTakenReward':0.,'timeoutReward':-.1,'dodgeReward':.02,'facingReward':.001}
        turn={**base,'trainingProfile':'quick-ppo-turn-close-v1','aimControl':'turn-rate-v1',
              'approachReward':.01,'facingOnlyNear':True,'startDistribution':'close-angle-v1'}
        self.assertEqual(bridge.config_for(base),bridge.config_for(turn))
        for change in ({'aimControl':'absolute-vector-v1'},{'approachReward':0.},{'facingOnlyNear':False},
                       {'startDistribution':'uniform-angle-v1'}):
            with self.assertRaises(ValueError):bridge.config_for({**turn,**change})

    def test_wide_continuation_freezes_parent_and_rejects_bad_sources(self):
        base={**overnight_settings(),'targetSteps':500000,'trainingProfile':'quick-ppo-turn-wide-v1',
              'damageTakenReward':0.,'timeoutReward':-.1,'dodgeReward':.02,'facingReward':.001,
              'aimControl':'turn-rate-v1','approachReward':.01,'facingOnlyNear':True,'initializeFromRunId':'parent'}
        config=bridge.config_for(base)
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp);parent=root/'parent';child=root/'child';child.mkdir();parent.mkdir()
            (parent/'settings.json').write_text(json.dumps(base))
            (parent/'training-status.json').write_text(json.dumps(dict(state='completed')))
            checkpoint=parent/'trainer/checkpoint/ArenaDuel/checkpoint.pt';checkpoint.parent.mkdir(parents=True);checkpoint.write_bytes(b'fixture weights')
            bridge.freeze_initialization(child,base,config)
            self.assertEqual((child/'initial-policy.pt').read_bytes(),b'fixture weights')
            checkpoint.write_bytes(b'modified original')
            self.assertEqual((child/'initial-policy.pt').read_bytes(),b'fixture weights')
            self.assertEqual(config['behaviors']['ArenaDuel']['init_path'],str((child/'initial-policy.pt').resolve()))
            with self.assertRaises(ValueError):bridge.freeze_initialization(child,{**base,'initializeFromRunId':'../parent'},config)
        with self.assertRaises(ValueError):bridge.config_for({**base,'initializeFromRunId':''})

    def test_metrics_retry_preserves_events_after_read_lock(self):
        from unittest.mock import patch
        from torch.utils.tensorboard import SummaryWriter
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            with SummaryWriter(str(root / 'trainer' / 'fixture' / 'ArenaDuel')) as writer:
                writer.add_scalar('Arena/Test', .5, 20000)
                writer.flush()
            original = Path.open
            def locked(path, *args, **kwargs):
                if path.name == 'metrics.jsonl':
                    raise PermissionError('fixture lock')
                return original(path, *args, **kwargs)
            seen = set()
            with patch.object(Path, 'open', locked), patch.object(bridge.time, 'sleep'):
                with self.assertRaises(PermissionError):
                    bridge.collect_metrics(root, seen)
            self.assertEqual(seen, set())
            self.assertEqual(bridge.collect_metrics(root, seen), 20000)
            bridge.collect_metrics(root, seen)
            rows = (root / 'metrics.jsonl').read_text().splitlines()
            self.assertEqual(len(rows), 1)

    def test_rate_screen_changes_only_learning_rate_and_freezes_exact_checkpoint(self):
        base={**overnight_settings(),'targetSteps':250000,'trainingProfile':'quick-ppo-rate-control-v1',
              'damageTakenReward':0.,'timeoutReward':-.1,'dodgeReward':.02,'facingReward':.001,
              'aimControl':'turn-rate-v1','approachReward':.01,'facingOnlyNear':True,
              'initializeFromRunId':'parent','initializeFromCheckpoint':'ArenaDuel-249876.pt'}
        control=bridge.config_for(base)
        repeat=bridge.config_for({**base,'seed':4108})
        self.assertEqual(repeat['env_settings']['seed'],4108)
        repeat['env_settings']['seed']=4107
        self.assertEqual(control,repeat)
        for seed in (-1,4108.5,True):
            with self.assertRaises(ValueError):bridge.config_for({**base,'seed':seed})
        low=bridge.config_for({**base,'trainingProfile':'quick-ppo-rate-low-v1','learningRate':.00005})
        low['behaviors']['ArenaDuel']['hyperparameters']['learning_rate']=.0002
        self.assertEqual(control,low)
        self.assertEqual(control['behaviors']['ArenaDuel']['checkpoint_interval'],50000)
        self.assertEqual(control['behaviors']['ArenaDuel']['keep_checkpoints'],6)
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp); parent=root/'parent'; child=root/'child'; child.mkdir(); parent.mkdir()
            (parent/'settings.json').write_text(json.dumps(base))
            (parent/'training-status.json').write_text(json.dumps(dict(state='completed')))
            folder=parent/'trainer/checkpoint/ArenaDuel'; folder.mkdir(parents=True)
            (folder/'checkpoint.pt').write_bytes(b'wrong final weights')
            (folder/'ArenaDuel-249876.pt').write_bytes(b'correct midpoint weights')
            bridge.freeze_initialization(child,base,control)
            self.assertEqual((child/'initial-policy.pt').read_bytes(),b'correct midpoint weights')
            for name in ('../checkpoint.pt','/checkpoint.pt','checkpoint.pt'):
                with self.assertRaises(ValueError):bridge.config_for({**base,'initializeFromCheckpoint':name})
        for change in ({'targetSteps':500000},{'learningRate':.0001},{'initializeFromRunId':''}):
            with self.assertRaises(ValueError):bridge.config_for({**base,**change})

    def test_scalar_import_is_incremental(self):
        from torch.utils.tensorboard import SummaryWriter
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            with SummaryWriter(str(root / 'trainer' / 'fixture' / 'ArenaDuel')) as writer:
                writer.add_scalar('Environment/Cumulative Reward', -.5, 500)
                writer.add_scalar('Arena/Timeout fraction', 1, 500)
                writer.flush()
            seen = set()
            self.assertEqual(bridge.collect_metrics(root, seen), 500)
            bridge.collect_metrics(root, seen)
            rows = [json.loads(line) for line in (root / 'metrics.jsonl').read_text().splitlines()]
            self.assertEqual(len(rows), 2)
            self.assertTrue(all(r['step'] == 500 for r in rows))

    def test_status_atomic_overwrite(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / 'training-status.json'
            bridge.atomic_json(path, {'state': 'starting'})
            bridge.atomic_json(path, {'state': 'completed', 'steps': 10000})
            self.assertEqual(json.loads(path.read_text())['steps'], 10000)
            self.assertFalse(path.with_suffix('.tmp').exists())

    def test_timeout_diagnostic_distinguishes_pause_and_stall(self):
        from mlagents_envs.exception import UnityTimeOutException
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            error = UnityTimeOutException('test timeout')
            self.assertIn('communication failure', bridge.failure_message(error, root))
            path = root / 'unity-heartbeat.json'
            path.write_text(json.dumps({'editorPaused': True}))
            self.assertIn('Editor paused', bridge.failure_message(error, root))
            path.write_text(json.dumps({'editorPaused': False, 'timeScale': 10, 'simulationStep': 5266}))
            self.assertIn('5266', bridge.failure_message(error, root))
            path.write_text('{broken')
            self.assertIn('no readable heartbeat', bridge.failure_message(error, root))


if __name__ == '__main__':
    unittest.main()
