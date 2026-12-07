"""Unity dashboard bridge for the pinned ML-Agents 1.1.0 trainer.

The Unity game owns episodes. This process owns PPO, exports and TensorBoard metrics.
It never generates synthetic game results. Closing its stdin requests graceful stopping.
"""
import argparse
import contextlib
import importlib.metadata
import json
import os
from pathlib import Path
import sys
import socket
import threading
import time
import traceback
import _thread
import hashlib
import shutil
import re


AUDIT_PROFILE = 'pipeline-audit-v1'
RATE_PROFILES = ('quick-ppo-rate-control-v1', 'quick-ppo-rate-low-v1')
CUE_EXTENDED = ('quick-ppo-cue-extended-v1', 'quick-ppo-cue-extended-v2', 'quick-ppo-cue-5m-v2')
CUE_PROFILES = ('quick-ppo-cue-control-v1', 'quick-ppo-cue-treatment-v2')
DODGE_AUDIT_PROFILE = 'quick-ppo-dodge-audit-v1'
DEPTH_PROFILES = ('quick-ppo-depth-control-v1', 'quick-ppo-depth-treatment-v1')
RANGE_PROFILES = ('quick-ppo-range-control-v1', 'quick-ppo-range-penalty-v1')
FRAME_PROFILES = ('quick-ppo-frame-world-v1', 'quick-ppo-frame-opponent-v1')
RESEARCH_PROFILES = ('overnight-ppo-v1', 'quick-ppo-control-v1', 'quick-ppo-no-damage-taken-v1', 'quick-ppo-damage-scale10-v1', 'quick-ppo-combined-rewards-v1', 'quick-ppo-miss-penalty-v1', 'quick-ppo-turn-close-v1', 'quick-ppo-turn-wide-v1') + RATE_PROFILES + FRAME_PROFILES + RANGE_PROFILES + DEPTH_PROFILES + (DODGE_AUDIT_PROFILE,) + CUE_PROFILES + CUE_EXTENDED

def config_for(settings):
    """Build the exact saved preset; legacy configurations remain unchanged."""
    arenas = settings.get('parallelArenas', 1)
    if settings.get('algorithm') != 'PPO' or arenas not in (1, 4, 8, 16):
        raise ValueError('The terminal-only runs require PPO and 1, 4, 8 or 16 arenas.')
    if settings.get('mode') == 'self-play-smoke' and arenas != 1:
        raise ValueError('The connection smoke test always uses one arena.')
    profile = settings.get('trainingProfile', 'legacy-presets')
    five_m = profile == "quick-ppo-cue-5m-v2"
    extended = profile in CUE_EXTENDED
    if bool(settings.get('resumeFromRunId')) != extended:
        raise ValueError('Resume source does not match the saved profile.')
    cues = profile in CUE_PROFILES + CUE_EXTENDED
    expected_schema = 'attack-cues-v2' if profile in ('quick-ppo-cue-treatment-v2','quick-ppo-cue-extended-v2','quick-ppo-cue-5m-v2') else 'combat-v1'
    if (settings.get('observationSchema') or 'combat-v1') != expected_schema:
        raise ValueError('Observation schema does not match the saved profile.')
    range_screen = profile in RANGE_PROFILES
    rate = profile in RATE_PROFILES
    depth_screen = profile in DEPTH_PROFILES
    dodge_audit = profile == DODGE_AUDIT_PROFILE
    continuation_screen = rate or range_screen or depth_screen or dodge_audit
    expected_depth = .7 if profile == 'quick-ppo-depth-treatment-v1' else 1.
    if abs(settings.get('approachTargetFraction',1.) - expected_depth) > 1e-7:
        raise ValueError('Approach target does not match the saved profile.')
    frame = profile in FRAME_PROFILES
    expected_frame = 'opponent-v1' if profile == 'quick-ppo-frame-opponent-v1' else 'world-v1'
    if (settings.get('observationFrame') or 'world-v1') != expected_frame:
        raise ValueError('Observation/action frame does not match the saved profile.')
    if continuation_screen and (type(settings.get('seed')) is not int or settings['seed']<0):
        raise ValueError('Learning-rate screen requires a nonnegative integer training seed.')
    damage = settings.get('mode') == 'self-play-damage-rewards'
    if (profile=='quick-ppo-turn-wide-v1' or continuation_screen) and not settings.get('initializeFromRunId'):
        raise ValueError('Wider continuation requires a parent run.')
    if profile!='quick-ppo-turn-wide-v1' and not continuation_screen and settings.get('initializeFromRunId'):
        raise ValueError('Only the wider continuation may load a parent checkpoint.')
    if continuation_screen:
        if not re.fullmatch(r'ArenaDuel-\d+\.pt',settings.get('initializeFromCheckpoint','')):
            raise ValueError('Learning-rate screen requires a numbered parent checkpoint.')
    elif settings.get('initializeFromCheckpoint'):
        raise ValueError('Only the learning-rate screen may select an intermediate checkpoint.')
    turn = cues or continuation_screen or frame or profile in ('quick-ppo-turn-close-v1','quick-ppo-turn-wide-v1')
    combined = turn or profile in ('quick-ppo-combined-rewards-v1', 'quick-ppo-miss-penalty-v1')
    scale = 10. if profile == 'quick-ppo-damage-scale10-v1' else 1.
    taken = 0. if combined or profile == 'quick-ppo-no-damage-taken-v1' else -.003 * scale
    expected = {'damageDealtReward': .003 * scale, 'damageTakenReward': taken} if damage else {}
    if turn: expected['approachReward'] = .01
    if combined: expected.update(dodgeReward=.02, facingReward=.001)
    if bool(settings.get('rangeOnlyMissPenalty', False)) != range_screen:
        raise ValueError('Range-only miss mode does not match the selected profile.')
    if profile == 'quick-ppo-range-penalty-v1': expected['missedSwingReward'] = -.01
    if profile == 'quick-ppo-miss-penalty-v1': expected['missedSwingReward'] = -.005
    for key in ('damageDealtReward', 'damageTakenReward', 'healedReward', 'dodgeReward', 'facingReward', 'missedSwingReward', 'approachReward'):
        if abs(settings.get(key, 0) - expected.get(key, 0)) > 1e-8:
            raise ValueError('Rewards do not match the selected experiment preset.')
    baseline = settings.get('mode') in ('self-play-terminal-baseline', 'self-play-throughput', 'self-play-varied-angles', 'self-play-damage-rewards')
    config = {
        'behaviors': {'ArenaDuel': {
            'trainer_type': 'ppo',
            'hyperparameters': {'batch_size': settings['batchSize'], 'buffer_size': settings['bufferSize'],
                'learning_rate': settings['learningRate'], 'beta': .005, 'epsilon': .2,
                'lambd': .95, 'num_epoch': 3, 'learning_rate_schedule': 'linear'},
            'network_settings': {'normalize': True, 'hidden_units': settings['hiddenUnits'],
                'num_layers': settings['layers']},
            'reward_signals': {'extrinsic': {'gamma': .99, 'strength': 1.0}},
            'max_steps': settings['targetSteps'], 'time_horizon': 64, 'summary_freq': 5000 if baseline else 500,
            'checkpoint_interval': 50000 if baseline else 2500, 'keep_checkpoints': 41 if damage and settings['targetSteps'] == 2000000 else 4,
            # Global resets accompany team changes. Preserve enough per-arena time
            # to finish 750-tick episodes instead of resetting every 4000/N ticks.
            'self_play': {'save_steps': 1000, 'team_change': 4000 * arenas, 'swap_steps': 1000,
                'window': 4, 'play_against_latest_model_ratio': .5, 'initial_elo': 1200.0}
        }},
        'env_settings': {'seed': settings['seed'], 'num_envs': 1, 'num_areas': arenas,
            'timeout_wait': 60, 'max_lifetime_restarts': 0},
        'engine_settings': {'time_scale': 10, 'target_frame_rate': -1, 'capture_frame_rate': 60},
    }
    if profile in RESEARCH_PROFILES:
        quick = profile.startswith('quick-')
        required = dict(algorithm='PPO', mode='self-play-damage-rewards', parallelArenas=16,
                        targetSteps=5000000 if five_m else 2000000 if extended else 100000 if dodge_audit else 250000 if continuation_screen else 500000 if quick else 20000000, batchSize=1024, bufferSize=20480, hiddenUnits=256,
                        layers=2, seed=4113 if cues else 4112 if dodge_audit else 4111 if depth_screen else 4110 if range_screen else settings['seed'] if rate else 4109 if frame else 4107, startDistribution='close-angle-v1' if frame or profile=='quick-ppo-turn-close-v1' else 'uniform-angle-v1')
        if any(settings.get(k) != v for k, v in required.items()):
            raise ValueError('Overnight preset fields do not match ' + profile)
        for key, value in dict(learningRate=.00005 if profile=='quick-ppo-rate-low-v1' else .0002, trainingEpisodeSeconds=30.,
                               winReward=1., lossReward=-1., timeoutReward=-.1 if combined else -1.).items():
            if abs(settings.get(key, float('inf')) - value) > 1e-8:
                raise ValueError('Overnight preset field mismatch: ' + key)
        if turn and (settings.get('aimControl')!='turn-rate-v1' or settings.get('facingOnlyNear') is not True):
            raise ValueError('Turning setup requires turn-rate controls and near-facing guidance.')
        behavior = config['behaviors']['ArenaDuel']
        behavior['hyperparameters'].update(beta=.005, beta_schedule='linear', epsilon_schedule='constant')
        behavior['reward_signals']['extrinsic']['gamma'] = .999
        behavior.update(time_horizon=512, summary_freq=20000, checkpoint_interval=1000000, keep_checkpoints=21)
        if quick:
            behavior.update(summary_freq=10000, checkpoint_interval=125000, keep_checkpoints=5)
        if continuation_screen:
            behavior.update(checkpoint_interval=50000, keep_checkpoints=6)
        behavior['self_play'].update(save_steps=50000, team_change=200000, swap_steps=25000, window=10)
        config['torch_settings'] = {'device': 'cpu'}
    elif profile == AUDIT_PROFILE:
        required = dict(algorithm='PPO', mode='self-play-damage-rewards', parallelArenas=4,
                        targetSteps=50000, batchSize=128, bufferSize=1024, hiddenUnits=64,
                        layers=2, seed=4107, startDistribution='uniform-angle-v1')
        if any(settings.get(k) != v for k, v in required.items()):
            raise ValueError('Pipeline audit preset mismatch.')
        behavior = config['behaviors']['ArenaDuel']
        behavior['reward_signals']['extrinsic']['gamma'] = .999
        behavior.update(time_horizon=128, summary_freq=1000, checkpoint_interval=10000, keep_checkpoints=6)
        behavior['self_play'].update(save_steps=2000, team_change=12000, swap_steps=2000, window=4)
        config['torch_settings'] = {'device': 'cpu'}
    elif profile not in ('legacy-presets', ''):
        raise ValueError('Unknown training profile: ' + str(profile))
    return config


def atomic_json(path, value):
    temp = path.with_suffix('.tmp')
    temp.write_text(json.dumps(value, allow_nan=False), encoding='utf-8')
    for attempt in range(10):
        try:
            os.replace(temp, path)
            return
        except PermissionError:
            if attempt == 9:
                raise
            time.sleep(.05)


def collect_metrics(run, seen):
    from tensorboard.backend.event_processing.event_accumulator import EventAccumulator
    records = []
    pending_keys = set()
    maximum = 0
    for folder in sorted({p.parent for p in (run / 'trainer').rglob('events.out.tfevents.*')}):
        accumulator = EventAccumulator(str(folder), size_guidance={'scalars': 0})
        accumulator.Reload()
        for tag in accumulator.Tags().get('scalars', []):
            for event in accumulator.Scalars(tag):
                maximum = max(maximum, event.step)
                key = (str(folder), tag, event.step, event.wall_time)
                if key not in seen:
                    import math
                    if math.isfinite(event.value):
                        records.append({'step': event.step, 'metric': 'mlagents/' + tag, 'value': event.value})
                    pending_keys.add(key)
    if records:
        # Unity can briefly hold the file open while refreshing the dashboard.
        # Do not mark events consumed until the append succeeds.
        for attempt in range(10):
            try:
                with (run / 'metrics.jsonl').open('a', encoding='utf-8') as stream:
                    stream.writelines(json.dumps(row, allow_nan=False) + '\n' for row in records)
                break
            except PermissionError:
                if attempt == 9:
                    raise
                time.sleep(.05)
    seen.update(pending_keys)
    return maximum


def failure_message(error, run):
    if type(error).__name__ != 'UnityTimeOutException':
        return 'Trainer failed; see trainer.log'
    message = 'Unity stopped replying for 60 seconds; this is a communication failure, not an episode timeout.'
    path = run / 'unity-heartbeat.json'
    try:
        heartbeat = json.loads(path.read_text(encoding='utf-8-sig'))
        if heartbeat.get('editorPaused'):
            message += ' Last recorded state: Editor paused.'
        elif heartbeat.get('timeScale', 1) <= 0:
            message += ' Last recorded state: simulation time scale is zero.'
        else:
            message += ' Last recorded simulation tick: ' + str(heartbeat.get('simulationStep', 'unknown')) + '.'
        message += ' Check Unity Console; the last state is saved in unity-heartbeat.json.'
    except (OSError, ValueError):
        message += ' Check Unity Pause and Console; no readable heartbeat was available.'
    return message


def synchronous_manager(factory, options, count):
    """One Editor process (which may contain many arenas); no worker spawning."""
    from mlagents.trainers.simple_env_manager import SimpleEnvManager
    from mlagents_envs.side_channel.environment_parameters_channel import EnvironmentParametersChannel
    from mlagents_envs.side_channel.engine_configuration_channel import EngineConfigurationChannel, EngineConfig
    from mlagents_envs.side_channel.stats_side_channel import StatsSideChannel
    if count != 1:
        raise ValueError('The synchronous smoke bridge supports exactly one environment.')
    parameters, engine, stats = EnvironmentParametersChannel(), EngineConfigurationChannel(), StatsSideChannel()
    engine.set_configuration(EngineConfig(width=options.engine_settings.width, height=options.engine_settings.height,
        quality_level=options.engine_settings.quality_level, time_scale=options.engine_settings.time_scale,
        target_frame_rate=options.engine_settings.target_frame_rate, capture_frame_rate=options.engine_settings.capture_frame_rate))

    class WithStats(SimpleEnvManager):
        def _step(self):
            steps = super()._step()
            enriched = steps[0]._replace(environment_stats=stats.get_and_reset_stats())
            self.previous_step = enriched
            return [enriched]

    return WithStats(factory(0, [parameters, engine, stats]), parameters)


def freeze_initialization(run, settings, config):
    source_id=settings.get('initializeFromRunId')
    if not source_id: return
    if not re.fullmatch(r'[A-Za-z0-9_-]+',source_id): raise ValueError('Invalid source run ID.')
    source=run.parent/source_id
    saved=json.loads((source/'settings.json').read_text(encoding='utf-8-sig'))
    status=json.loads((source/'training-status.json').read_text())
    if saved.get('aimControl')!='turn-rate-v1' or status.get('state')!='completed':
        raise ValueError('Parent must be a completed turning-speed run.')
    if (saved.get('observationSchema') or 'combat-v1') != (settings.get('observationSchema') or 'combat-v1'):
        raise ValueError('Cannot initialize across observation schemas.')
    if (saved.get('observationFrame') or 'world-v1') != (settings.get('observationFrame') or 'world-v1'):
        raise ValueError('Parent observation/action frame mismatch; incompatible normalization and weights.')
    for key in ('hiddenUnits','layers'):
        if saved.get(key)!=settings.get(key): raise ValueError('Parent architecture mismatch: '+key)
    name=settings.get('initializeFromCheckpoint') or 'checkpoint.pt'
    if name!='checkpoint.pt' and not re.fullmatch(r'ArenaDuel-\d+\.pt',name):
        raise ValueError('Invalid source checkpoint filename.')
    checkpoint=(source/'trainer/checkpoint/ArenaDuel'/name).resolve()
    if checkpoint.parent!=(source/'trainer/checkpoint/ArenaDuel').resolve():
        raise ValueError('Source checkpoint escapes its run.')
    digest=lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
    before=digest(checkpoint)
    frozen=run/'initial-policy.pt'
    if frozen.exists(): raise ValueError('Initialization snapshot already exists; choose a fresh run.')
    shutil.copyfile(checkpoint,frozen)
    if digest(frozen)!=before or digest(checkpoint)!=before: raise ValueError('Parent changed during snapshot.')
    atomic_json(run/'initialization.json',dict(sourceRunId=source_id,sourcePath=str(checkpoint),sha256=before,
                                             frozenPath=str(frozen),resetTrainerSteps=True))
    config['behaviors']['ArenaDuel']['init_path']=str(frozen.resolve())


def prepare_resume(run, settings, config):
    source_id=settings.get('resumeFromRunId','')
    if not re.fullmatch(r'[A-Za-z0-9_-]+',source_id) or source_id==run.name:
        raise ValueError('Invalid resume source.')
    source=run.parent/source_id
    saved=json.loads((source/'settings.json').read_text(encoding='utf-8-sig'))
    status=json.loads((source/'training-status.json').read_text(encoding='utf-8-sig'))
    five_m=settings['trainingProfile']=='quick-ppo-cue-5m-v2'
    expected='quick-ppo-cue-treatment-v2' if settings['trainingProfile']=='quick-ppo-cue-extended-v2' else 'quick-ppo-cue-control-v1'
    if five_m: expected='quick-ppo-cue-extended-v2'
    if saved.get('trainingProfile')!=expected or status.get('state')!='completed' or saved.get('targetSteps')!=(2000000 if five_m else 500000):
        raise ValueError('Resume requires the matching completed source candidate.')
    for key in ('observationSchema','observationFrame','aimControl'):
        if saved.get(key)!=settings.get(key):raise ValueError('Resume interface mismatch: '+key)
    parent_config=config_for(saved)
    parent_config['behaviors']['ArenaDuel']['max_steps']=settings['targetSteps']
    if parent_config!=config:raise ValueError('Resume must preserve the matched trainer configuration.')
    for key in ('winReward','lossReward','timeoutReward','damageDealtReward','damageTakenReward','dodgeReward','facingReward','healedReward','missedSwingReward','approachReward','approachTargetFraction','facingOnlyNear','rangeOnlyMissPenalty','trainingEpisodeSeconds'):
        if saved.get(key)!=settings.get(key):raise ValueError('Resume gameplay mismatch: '+key)
    original=source/'trainer/checkpoint';target=run/'trainer/checkpoint'
    if target.exists():raise ValueError('Resume target already exists; choose a fresh copied run.')
    pt=original/'ArenaDuel/checkpoint.pt'
    if not pt.is_file():raise ValueError('Missing resume checkpoint.')
    files=list(original.rglob('*.pt'))+list(original.rglob('*.onnx'))
    hashes={p.relative_to(original).as_posix():hashlib.sha256(p.read_bytes()).hexdigest() for p in files}
    for p in files:
        dest=target/p.relative_to(original);dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(p,dest)
    manager_path=original/'run_logs/training_status.json'
    manager=json.loads(manager_path.read_text(encoding='utf8'))
    def relocate(value):
        if isinstance(value,dict):return {k:relocate(v) for k,v in value.items()}
        if isinstance(value,list):return [relocate(v) for v in value]
        if isinstance(value,str) and str(original) in value:return value.replace(str(original),str(target))
        return value
    manager=relocate(manager)
    # Checkpoint pruning must never touch an original run.
    def check_paths(value):
        if isinstance(value,dict):
            for k,v in value.items():
                if k=='file_path' and Path(v).resolve().is_relative_to(target.resolve()) is False:raise ValueError('Unsafe checkpoint manager path.')
                if k=='auxillary_file_paths' and any(not Path(p).resolve().is_relative_to(target.resolve()) for p in v):raise ValueError('Unsafe auxiliary path.')
                check_paths(v)
        elif isinstance(value,list):
            for v in value:check_paths(v)
    check_paths(manager)
    (target/'run_logs').mkdir(parents=True,exist_ok=True);atomic_json(target/'run_logs/training_status.json',manager)
    for name,digest in hashes.items():
        if hashlib.sha256((original/name).read_bytes()).hexdigest()!=digest or hashlib.sha256((target/name).read_bytes()).hexdigest()!=digest:raise ValueError('Resume snapshot changed during copy.')
    atomic_json(run/'resume.json',dict(sourceRunId=source_id,sourceReportedSteps=status['steps'],sourceCheckpointSha256=hashes['ArenaDuel/checkpoint.pt'],sourceFiles=hashes,resetTrainerSteps=False,optimizerRestored=True,historyRebuilt=True))


def train(run, manager_factory=None):
    settings = json.loads((run / 'settings.json').read_text(encoding='utf-8-sig'))
    config = config_for(settings)
    try:
        prepare_resume(run,settings,config) if settings.get("resumeFromRunId") else freeze_initialization(run,settings,config)
    except Exception:
        atomic_json(run/'training-status.json',dict(state='failed',message='Parent checkpoint initialization failed.',error=traceback.format_exc()))
        return 1
    if settings.get('trainingProfile') in (*RESEARCH_PROFILES, AUDIT_PROFILE):
        import torch
        torch.set_num_threads(4)
        torch.set_num_interop_threads(1)
    # JSON is also valid YAML; use the exact saved configuration for ML-Agents.
    configuration = run / 'trainer-config.yaml'
    configuration.write_text(json.dumps(config, indent=2), encoding='utf-8')
    started = time.monotonic()
    status = {'state': 'starting', 'message': 'Starting Python trainer', 'steps': 0,
              'parallelArenas': settings.get('parallelArenas', 1), 'stepsPerSecond': 0.0,
              'checkpoint': '', 'elapsedSeconds': 0.0, 'error': ''}
    stop = threading.Event()
    done = threading.Event()
    seen = set()
    audit = None
    log_path = run / 'trainer.log'

    def publish():
        status['elapsedSeconds'] = time.monotonic() - started
        status['stepsPerSecond'] = status['steps'] / max(status['elapsedSeconds'], .001)
        atomic_json(run / 'training-status.json', status)

    def monitor():
        while not done.wait(.5):
            try:
                text = log_path.read_text(encoding='utf-8', errors='replace')[-65536:] if log_path.exists() else ''
                console = run / 'trainer-console.log'
                if console.exists():
                    text += console.read_text(encoding='utf-8', errors='replace')[-65536:]
                if not stop.is_set():
                    if 'Connected to Unity environment' in text:
                        status.update(state='training', message='Connected to Unity; self-play running')
                    elif 'Listening on port' in text:
                        status.update(state='waiting-for-unity', message='Ready for Unity connection on port 5004')
                    elif status['state'] == 'starting':
                        # Worker stdout redirection varies between Windows/Editor setups.
                        # Confirm the real listener rather than relying only on log text.
                        try:
                            with socket.create_connection(('127.0.0.1', 5004), timeout=.2):
                                status.update(state='waiting-for-unity', message='Ready for Unity connection on port 5004')
                        except OSError:
                            pass
                    episodes = run / 'episodes.jsonl'
                    if episodes.exists() and episodes.stat().st_size > 0:
                        status.update(state='training', message='Connected to Unity; completed self-play episodes recorded')
                status['steps'] = max(status['steps'], collect_metrics(run, seen))
                checkpoints = sorted((run / 'trainer').rglob('ArenaDuel.onnx'))
                if checkpoints:
                    status['checkpoint'] = str(checkpoints[-1].resolve())
                publish()
            except Exception as error:
                # Surface telemetry problems; do not turn an incomplete sample into a zero.
                status['error'] = 'Telemetry: ' + str(error)

    def read_commands():
        command = None
        try:
            for line in sys.stdin:
                if line.strip() == 'stop':
                    command = 'stop'
                    break
        finally:
            if not done.is_set():
                stop.set()
                # On normal completion ML-Agents may end Editor Play Mode. Allow its
                # final export/cleanup to finish before interpreting stdin EOF as a stop.
                if command != 'stop' and done.wait(2):
                    return
                status.update(state='stopping', message='Stopping and saving the trainer')
                _thread.interrupt_main()

    publish()
    try:
        with log_path.open('w', encoding='utf-8', buffering=1) as log, contextlib.redirect_stdout(log), contextlib.redirect_stderr(log):
            # Do not accidentally attach Unity to an unrelated trainer on the fixed Editor port.
            with socket.socket() as probe:
                probe.bind(('127.0.0.1', 5004))
            from mlagents.trainers import learn
            # The pinned trainer exposes its environment-manager constructor here.
            # Only this one-arena bridge substitutes it; PPO/self-play/export remain toolkit code.
            learn.SubprocessEnvManager = manager_factory or synchronous_manager
            versions = {name: importlib.metadata.version(name) for name in
                        ('mlagents', 'mlagents-envs', 'torch', 'numpy', 'tensorboard', 'setuptools')}
            (run / 'python-versions.json').write_text(json.dumps(versions, indent=2), encoding='utf-8')
            if versions['mlagents'] != '1.1.0' or versions['mlagents-envs'] != '1.1.0':
                raise RuntimeError('Use the pinned ML-Agents 1.1.0 Python environment.')
            if settings.get('trainingProfile') == AUDIT_PROFILE:
                from pipeline_audit import PipelineAudit
                audit = PipelineAudit(run)
                audit.install()
            worker = threading.Thread(target=monitor, daemon=True)
            worker.start()
            threading.Thread(target=read_commands, daemon=True).start()
            sys.argv = ['mlagents-learn', str(configuration), '--run-id=checkpoint',
                        '--results-dir=' + str(run / 'trainer')]
            if settings.get("resumeFromRunId"): sys.argv.append("--resume")
            learn.main()
    except KeyboardInterrupt:
        stop.set()
    except Exception as error:
        status.update(state='failed', message=failure_message(error, run), error=traceback.format_exc())
        with log_path.open('a', encoding='utf-8') as log:
            log.write(status['error'])
    finally:
        done.set()
        if 'worker' in locals():
            worker.join(timeout=5)
        try:
            status['steps'] = max(status['steps'], collect_metrics(run, seen))
        except Exception as error:
            status['error'] = status['error'] or ('Telemetry: ' + str(error))
        checkpoints = sorted((run / 'trainer').rglob('ArenaDuel.onnx'))
        if checkpoints:
            status['checkpoint'] = str(checkpoints[-1].resolve())
        if status['state'] != 'failed':
            if status['checkpoint'] and status['steps'] >= settings['targetSteps']:
                status.update(state='completed', message='Training finished; checkpoint exported.')
            elif stop.is_set():
                status.update(state='stopped', message='Stopped. Export saved if training had started.')
            else:
                status.update(state='failed', message='Trainer exited before the target; see trainer.log.')
        if audit is not None:
            end_state, end_message = status['state'], status['message']
            def waiting():
                status.update(state='audit-awaiting-unity', message='Training stopped; finalizing Unity/Python trace comparison.')
                publish()
            try:
                report = audit.finish(end_state == 'completed', waiting)
                status.update(state=end_state, message='Pipeline audit: ' + report['state'] + '. See pipeline-audit/report.json.')
                if report['state'] != 'passed': status['error'] = 'Pipeline audit failed or is incomplete; inspect its report.'
            except Exception:
                status.update(state='failed', message='Pipeline audit report failed.', error=traceback.format_exc())
        publish()
    return 1 if status['state'] == 'failed' else 0


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run-dir', type=Path, required=True)
    args = parser.parse_args()
    raise SystemExit(train(args.run_dir.resolve()))

