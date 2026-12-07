"""Optional real PPO/ONNX export check using a toy protocol fixture, never game results."""
import importlib.util
import json
import os
from pathlib import Path
import sys
import threading
import time
import numpy as np
from mlagents_envs.base_env import (BaseEnv, BehaviorSpec, ObservationSpec, DimensionProperty,
    ObservationType, ActionSpec, DecisionSteps, TerminalSteps)
from mlagents_envs.side_channel.environment_parameters_channel import EnvironmentParametersChannel
from mlagents.trainers.simple_env_manager import SimpleEnvManager
from mlagents.trainers import learn

first_step = threading.Event()


class ToyEnv(BaseEnv):
    def __init__(self, agents=1):
        self.tick = 0
        self.agents = agents
        obs = ObservationSpec((35,), (DimensionProperty.NONE,), ObservationType.DEFAULT, 'state')
        self.spec = BehaviorSpec([obs], ActionSpec(4, np.array([5], dtype=np.int32)))
    @property
    def behavior_specs(self):
        return {'ArenaDuel?team=0': self.spec, 'ArenaDuel?team=1': self.spec}
    def reset(self): self.tick = 0
    def step(self):
        self.tick += 1
        first_step.set()
    def close(self): pass
    def set_actions(self, behavior_name, action): pass
    def set_action_for_agent(self, behavior_name, agent_id, action): pass
    def get_steps(self, behavior_name):
        team = int(behavior_name[-1])
        obs = [np.zeros((self.agents, 35), dtype=np.float32)]
        ids = np.arange(self.agents, dtype=np.int32) * 2 + team
        zeros = np.zeros(self.agents, dtype=np.float32)
        groups = np.zeros(self.agents, dtype=np.int32)
        if self.tick > 0 and self.tick % 4 == 0:
            reward = np.full(self.agents, 1 if team == 0 else -1, dtype=np.float32)
            return DecisionSteps.empty(self.spec), TerminalSteps(obs, reward, np.zeros(self.agents, dtype=bool), ids, groups, zeros)
        return DecisionSteps(obs, zeros, ids, None, groups, zeros), TerminalSteps.empty(self.spec)


if __name__ == '__main__':
    output = Path(sys.argv[1]).resolve()
    stopping = '--stop' in sys.argv[2:]
    overnight = '--overnight' in sys.argv[2:]
    arenas = next((int(a.split('=')[1]) for a in sys.argv[2:] if a.startswith('--arenas=')), 1)
    if overnight:
        arenas = 16
    output.mkdir(parents=True, exist_ok=True)
    spec = importlib.util.spec_from_file_location('bridge', Path(__file__).resolve().parents[1] / 'run_self_play.py')
    bridge = importlib.util.module_from_spec(spec); spec.loader.exec_module(bridge)
    # Test budgets scale here only to exercise both team phases at each batch size.
    # The real throughput presets use the same TOTAL budget for all arena counts.
    config = bridge.config_for(dict(algorithm='PPO', parallelArenas=arenas, batchSize=16, bufferSize=64,
        learningRate=.0003, hiddenUnits=16, layers=2, targetSteps=128 * arenas, seed=4107))
    behavior = config['behaviors']['ArenaDuel']
    if stopping:
        behavior['max_steps'] = 100000
    behavior.update(summary_freq=16 * arenas, checkpoint_interval=64 * arenas)
    behavior['self_play'].update(save_steps=16, team_change=64 * arenas, swap_steps=16)
    fixture_settings = {'targetSteps': behavior['max_steps'], 'parallelArenas': arenas, 'fixture': True}
    if overnight:
        settings_path = next(a.split('=', 1)[1] for a in sys.argv[2:] if a.startswith('--settings='))
        fixture_settings = json.loads(Path(settings_path).read_text(encoding='utf-8-sig'))
        # Validate the actual C# preset, then shorten only the fixture schedule.
        config = bridge.config_for(fixture_settings)
        behavior = config['behaviors']['ArenaDuel']
        behavior.update(max_steps=32768, summary_freq=4096, checkpoint_interval=16384)
        behavior['self_play'].update(save_steps=8192, team_change=16384, swap_steps=4096)
        fixture_settings.update(targetSteps=32768, fixture=True, originalTargetSteps=20000000)
    learn.create_environment_factory = lambda *a, **k: (lambda worker, channels: ToyEnv(arenas))
    (output / 'settings.json').write_text(json.dumps(fixture_settings), encoding='utf-8')
    bridge.config_for = lambda settings: config
    # Keep stdin open, as the Unity parent would, until normal trainer completion.
    read_fd, write_fd = os.pipe()
    sys.stdin = os.fdopen(read_fd)
    if stopping:
        def stop_after_training_starts():
            assert first_step.wait(30), 'Toy trainer never started'
            time.sleep(.2)
            os.write(write_fd, b'stop\n')
        threading.Thread(target=stop_after_training_starts, daemon=True).start()
    try:
        result = bridge.train(output)
    finally:
        os.close(write_fd)
    status = json.loads((output / 'training-status.json').read_text())
    assert result == 0 and status['state'] == ('stopped' if stopping else 'completed'), status
    assert status['checkpoint'], status
    if not stopping:
        assert status['steps'] >= 128 * arenas, status
    assert status['parallelArenas'] == arenas, status
    if not stopping:
        assert status['stepsPerSecond'] > 0 and (output / 'metrics.jsonl').is_file(), status
    else:
        # An early stop may precede the first summary; never invent metrics.
        assert status['stepsPerSecond'] >= 0, status
    model = Path(status['checkpoint'])
    assert model.is_file() and model.stat().st_size > 0, 'ONNX export missing'
    import onnx
    onnx.checker.check_model(str(model))
    print('PASS: real PPO/self-play trainer exported valid ONNX; status:', status['state'], '. This is not an arena rollout.')
