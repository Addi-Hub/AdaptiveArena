"""Read-only instrumentation for the pinned ML-Agents 1.1.0 pipeline.

Hooks call the original methods unchanged and are installed only in the audit process.
The report verifies transport/updates, never combat quality.
"""
import collections
import hashlib
import json
from pathlib import Path
import time
from unittest.mock import patch
import numpy as np


def state_hash(state):
    digest = hashlib.sha256()
    for key, tensor in sorted(state.items()):
        data = tensor.detach().cpu().contiguous().numpy()
        digest.update(key.encode()); digest.update(str(data.shape).encode()); digest.update(data.tobytes())
    return digest.hexdigest()


def parameter_hash(policy):
    return state_hash(dict(policy.actor.named_parameters()))


def team_of(behavior):
    return int(behavior.rsplit('?team=', 1)[1])


class PipelineAudit:
    def __init__(self, run):
        self.folder = Path(run) / 'pipeline-audit'
        self.folder.mkdir(parents=True, exist_ok=True)
        self.wire = (self.folder / 'python.jsonl').open('w', encoding='utf-8', buffering=65536)
        self.events = (self.folder / 'events.jsonl').open('w', encoding='utf-8', buffering=65536)
        self.counts = collections.Counter()
        self.failures = []
        self.ghosts = {}
        self.patchers = []
        self.swaps = 0
        self.learning_teams = set()
        self.updated_teams = set()
        self.trajectory_teams = set()

    def write(self, row):
        self.wire.write(json.dumps(row, allow_nan=False, separators=(',', ':')) + '\n')

    def event(self, event, **values):
        self.events.write(json.dumps(dict(event=event, **values), allow_nan=False) + '\n')
        self.counts[event] += 1

    def fail(self, message):
        self.counts['violations'] += 1
        if len(self.failures) < 20:
            self.failures.append(message)

    def hook(self, cls, method, wrapper):
        original = getattr(cls, method)
        replacement = wrapper(original)
        patcher = patch.object(cls, method, replacement)
        patcher.start(); self.patchers.append(patcher)

    def install(self):
        from mlagents_envs.environment import UnityEnvironment
        from mlagents.trainers.ghost.trainer import GhostTrainer
        from mlagents.trainers.ppo.trainer import PPOTrainer
        from mlagents.trainers.trainer.on_policy_trainer import OnPolicyTrainer
        audit = self

        def raw_wrapper(original):
            def call(env, output):
                result = original(env, output)
                env._arena_audit_message = getattr(env, '_arena_audit_message', -1) + 1
                for behavior, values in output.rl_output.agentInfos.items():
                    for info in values.value:
                        if not behavior.startswith('ArenaDuel?team='): continue
                        obs = list(info.observations[0].float_data.data)
                        audit.write(dict(kind='received', message=env._arena_audit_message, team=team_of(behavior),
                            agentId=int(info.id), terminal=bool(info.done), reward=float(info.reward), obs=obs))
                return result
            return call
        self.hook(UnityEnvironment, '_update_behavior_specs', raw_wrapper)

        def state_wrapper(original):
            def call(env, output):
                result = original(env, output)
                for behavior, pair in env._env_state.items():
                    if not behavior.startswith('ArenaDuel?team='): continue
                    for terminal, steps in zip((False, True), pair):
                        for i, agent in enumerate(steps.agent_id):
                            audit.write(dict(kind='converted', message=env._arena_audit_message, team=team_of(behavior),
                                agentId=int(agent), terminal=terminal, reward=float(steps.reward[i]), obs=steps.obs[0][i].tolist()))
                return result
            return call
        self.hook(UnityEnvironment, '_update_state', state_wrapper)

        def action_wrapper(original):
            def call(env, actions):
                result = original(env, actions)
                for behavior, values in result.rl_input.agent_actions.items():
                    if not behavior.startswith('ArenaDuel?team='): continue
                    ids = env._env_state[behavior][0].agent_id
                    for agent, action in zip(ids, values.value):
                        audit.write(dict(kind='sent-action', team=team_of(behavior), agentId=int(agent),
                            continuous=list(action.continuous_actions), discrete=list(action.discrete_actions)))
                return result
            return call
        self.hook(UnityEnvironment, '_generate_step_input', action_wrapper)

        def reset_wrapper(original):
            def call(env):
                result = original(env)
                audit.write(dict(kind='reset-command'))
                return result
            return call
        self.hook(UnityEnvironment, '_generate_reset_input', reset_wrapper)


        def close_wrapper(original):
            def call(env, *args, **kwargs):
                # Persist before the toolkit sends QUIT; Unity can then identify
                # local zero-action callbacks after the final exchange.
                (audit.folder / 'python-close-started.json').write_text('{}', encoding='utf-8')
                audit.write(dict(kind='close-command'))
                return original(env, *args, **kwargs)
            return call
        self.hook(UnityEnvironment, '_close', close_wrapper)

        def init_wrapper(original):
            def call(ghost, *args, **kwargs):
                result = original(ghost, *args, **kwargs)
                audit.ghosts[id(ghost.trainer)] = ghost
                return result
            return call
        self.hook(GhostTrainer, '__init__', init_wrapper)

        def trajectory_wrapper(original):
            def call(trainer, trajectory):
                ghost = audit.ghosts.get(id(trainer))
                team = team_of(trajectory.behavior_id)
                audit.trajectory_teams.add(team)
                audit.counts['routed_trajectories'] += 1
                if ghost is None or team != ghost._learning_team:
                    audit.fail('PPO received a trajectory outside the active learning team: ' + trajectory.behavior_id)
                return original(trainer, trajectory)
            return call
        self.hook(PPOTrainer, '_process_trajectory', trajectory_wrapper)

        def update_wrapper(original):
            def call(trainer):
                ghost = audit.ghosts.get(id(trainer))
                team = ghost._learning_team if ghost is not None else -1
                before = parameter_hash(trainer.policy)
                frozen = {name: state_hash(policy.actor.state_dict()) for name, policy in ghost.policies.items()
                          if team_of(name) != team} if ghost is not None else {}
                result = original(trainer)
                after = parameter_hash(trainer.policy)
                changed = before != after
                if changed: audit.updated_teams.add(team)
                for name, expected in frozen.items():
                    audit.counts['frozen_update_checks'] += 1
                    if state_hash(ghost.policies[name].actor.state_dict()) != expected:
                        audit.fail('Optimizer modified frozen opponent ' + name)
                audit.event('ppo_update', step=int(trainer.get_step), team=int(team), changed=changed,
                            before=before, after=after)
                return result
            return call
        self.hook(OnPolicyTrainer, '_update_policy', update_wrapper)

        def advance_wrapper(original):
            def call(ghost):
                team = ghost._learning_team
                before = {name: state_hash(policy.actor.state_dict()) for name, policy in ghost.policies.items()
                          if team_of(name) != team}
                swaps = audit.swaps
                result = original(ghost)
                audit.learning_teams.add(ghost._learning_team)
                if team != ghost._learning_team:
                    audit.event('team_change', step=int(ghost.get_step), previous=team, current=ghost._learning_team)
                elif audit.swaps == swaps:
                    for name, expected in before.items():
                        audit.counts['frozen_between_swap_checks'] += 1
                        if state_hash(ghost.policies[name].actor.state_dict()) != expected:
                            audit.fail('Frozen opponent changed between authorized swaps: ' + name)
                return result
            return call
        self.hook(GhostTrainer, 'advance', advance_wrapper)

        def swap_wrapper(original):
            def call(ghost):
                result = original(ghost)
                audit.swaps += 1
                candidates = {state_hash(values) for snapshot in ghost.policy_snapshots for values in snapshot.values()}
                candidates.update(state_hash(v) for v in ghost.current_policy_snapshot.values())
                for name, policy in ghost.policies.items():
                    if team_of(name) == ghost._learning_team: continue
                    value = state_hash(policy.actor.state_dict())
                    if value not in candidates: audit.fail('Swapped opponent does not match an available historical/current snapshot.')
                audit.event('opponent_swap', step=int(ghost.get_step), team=ghost._learning_team,
                            opponent=str(ghost.current_opponent), pool=len(ghost.policy_snapshots))
                return result
            return call
        self.hook(GhostTrainer, '_swap_snapshots', swap_wrapper)

        def snapshot_wrapper(original):
            def call(ghost):
                result = original(ghost)
                audit.event('snapshot_saved', step=int(ghost.get_step), pool=len(ghost.policy_snapshots))
                return result
            return call
        self.hook(GhostTrainer, '_save_snapshot', snapshot_wrapper)

    def finish(self, trainer_completed, publish_waiting):
        for patcher in reversed(self.patchers): patcher.stop()
        self.wire.close(); self.events.close()
        publish_waiting()
        deadline = time.monotonic() + 15
        while not (self.folder / 'unity-finished.json').exists() and time.monotonic() < deadline:
            time.sleep(.1)
        report = compare_transport(self.folder)
        checks = report['checks']
        checks.update(trainer_completed=bool(trainer_completed), policy_weights_updated=bool(self.updated_teams >= {0, 1}),
                      both_teams_routed=bool(self.trajectory_teams >= {0, 1}), both_teams_learned=bool(self.learning_teams >= {0, 1}),
                      optimizer_preserved_frozen_opponents=self.counts['frozen_update_checks'] > 0 and not self.failures,
                      snapshots_and_swaps_observed=self.counts['snapshot_saved'] > 1 and self.counts['opponent_swap'] > 1,
                      frozen_between_swaps_verified=self.counts['frozen_between_swap_checks'] > 0 and not self.failures,
                      no_instrumentation_violations=not self.failures)
        report.update(counts=dict(self.counts), learningTeams=sorted(t for t in self.learning_teams if t is not None),
                      updatedTeams=sorted(self.updated_teams), trajectoryTeams=sorted(self.trajectory_teams), failures=self.failures,
                      scope='Short diagnostic of the pinned Unity/Python training pipeline, not evidence of combat strength')
        report['state'] = 'passed' if all(checks.values()) else 'failed-or-incomplete'
        (self.folder / 'report.json').write_text(json.dumps(report, indent=2), encoding='utf-8')
        return report


def load_rows(path):
    if not path.exists(): return []
    return [json.loads(line) for line in path.read_text(encoding='utf-8-sig').splitlines() if line.strip()]


def compare_transport(folder):
    folder = Path(folder)
    unity = load_rows(folder / 'unity.jsonl')
    python = load_rows(folder / 'python.jsonl')
    grouped = lambda rows, kind: _group(rows, kind)
    close_commands = sum(r['kind']=='close-command' for r in python)
    disconnected = [r for r in unity if r['kind'] in ('observation','action')
                    and (not r.get('communicatorOn',True) or r.get('transportClosing',False))]
    connected = [r for r in unity if r.get('communicatorOn',True) and not r.get('transportClosing',False)]
    reset_commands = sum(r['kind']=='reset-command' for r in python)
    reset_noops = []
    last = {}
    filtered = []
    reset_by_agent = collections.Counter()
    for row in connected:
        if row['kind'] != 'action':
            filtered.append(row); continue
        key=(row['team'],row['agentId'])
        previous=last.get(key)
        reset = (previous is not None and row.get('tick')==0 and previous.get('tick',0)>0
                 and row.get('epoch',0)>previous.get('epoch',0)
                 and all(v==0 for v in row['continuous']+row['discrete']))
        last[key]=row
        if reset:
            reset_noops.append(row);reset_by_agent[key]+=1
        else:filtered.append(row)
    sent = grouped(filtered, 'observation'); received = grouped(python, 'received')
    actions = grouped(python, 'sent-action'); applied = grouped(filtered, 'action')
    mismatches = []
    mismatch_counts = collections.Counter()
    observation_pairs = action_pairs = 0
    for label, left, right, fields in [('observation/reward', sent, received, ('obs', 'reward')),
                                      ('action', actions, applied, ('continuous', 'discrete'))]:
        for key in sorted(set(left) | set(right)):
            a, b = left.get(key, []), right.get(key, [])
            if len(a) != len(b):
                mismatch_counts[label] += 1
                if len(mismatches) < 30: mismatches.append(dict(kind=label, key=str(key), sent=len(a), received=len(b)))
            for i, (x, y) in enumerate(zip(a, b)):
                if all(np.allclose(x[f], y[f], atol=1e-6, rtol=1e-6) for f in fields):
                    if label == 'action': action_pairs += 1
                    else: observation_pairs += 1
                else:
                    mismatch_counts[label] += 1
                    if len(mismatches) < 30: mismatches.append(dict(kind=label, key=str(key), index=i, detail='value mismatch'))
    raw = {(r['message'], r['team'], r['agentId'], r['terminal']): r for r in python if r['kind']=='received'}
    converted = [r for r in python if r['kind']=='converted']
    conversion_errors = 0
    for row in converted:
        match = raw.get((row['message'], row['team'], row['agentId'], row['terminal']))
        if match is None or not np.allclose(row['obs'], match['obs'], atol=1e-6, rtol=1e-6) or abs(row['reward']-match['reward'])>1e-6:
            conversion_errors += 1
    terminals = sum(r['terminal'] for r in python if r['kind']=='received')
    damage_events = [r for r in unity if r['kind']=='reward' and r.get('source') in ('hit', 'damage')]
    return dict(schemaVersion=3, checks=dict(unity_trace_closed=(folder/'unity-finished.json').exists(),
                lifecycle_boundaries_verified=all(r.get('reward',0)==0 and not r.get('terminal',False)
                    and (r['kind']!='action' or all(v==0 for v in r['continuous']+r['discrete'])) for r in disconnected)
                    and all(n<=reset_commands for n in reset_by_agent.values())
                    and (not any(r.get('transportClosing',False) for r in disconnected) or close_commands>0),
                observations_and_rewards_match=observation_pairs>0 and not mismatch_counts['observation/reward'],
                actions_match=action_pairs>0 and not mismatch_counts['action'],
                protobuf_conversion_matches=len(converted)>0 and conversion_errors==0,
                terminal_samples_received=terminals>0, damage_reward_events_observed=len(damage_events)>0),
                transport=dict(observationPairs=observation_pairs, actionPairs=action_pairs, convertedSamples=len(converted),
                               excludedDisconnectedSamples=len(disconnected), closeCommands=close_commands, mismatchCounts=dict(mismatch_counts), resetNoOpActions=len(reset_noops), resetCommands=reset_commands,
                               conversionErrors=conversion_errors, terminalSamples=terminals, damageEvents=len(damage_events), mismatches=mismatches[:30]))


def _group(rows, kind):
    groups = collections.defaultdict(list)
    for row in rows:
        if row['kind']==kind:
            key = (row['team'], row['agentId'], row.get('terminal', False))
            groups[key].append(row)
    return groups
