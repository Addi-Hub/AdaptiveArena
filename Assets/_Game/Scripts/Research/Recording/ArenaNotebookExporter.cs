using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

public static class ArenaNotebookExporter
{
    private static string Quote(string text)
    {
        var result = new StringBuilder("\"");
        foreach (char c in text)
            switch (c)
            {
                case '\\': result.Append("\\\\"); break;
                case '"': result.Append("\\\""); break;
                case '\n': result.Append("\\n"); break;
                case '\r': result.Append("\\r"); break;
                case '\t': result.Append("\\t"); break;
                default:
                    if (c < 32) result.Append("\\u" + ((int)c).ToString("x4"));
                    else result.Append(c);
                    break;
            }
        return result.Append('"').ToString();
    }

    public static string Export()
    {
        return Export(ArenaExperimentStore.Snapshot(), Path.Combine(ArenaExperimentStore.Root, "AdaptiveArena-master.ipynb"));
    }

    public static string Export(ArenaMasterSnapshot snapshot, string destination)
    {
        var cells = new List<string>();
        void Add(string type, string source)
        {
            cells.Add("{\"cell_type\":" + Quote(type) + ",\"id\":\"arena-" + cells.Count +
                "\",\"metadata\":{},\"source\":[" + Quote(source) + "]" +
                (type == "code" ? ",\"execution_count\":null,\"outputs\":[]" : "") + "}");
        }
        void Markdown(string text) => Add("markdown", text);
        void Code(string text) => Add("code", text);

        Markdown("# Adaptive Arena — master research notebook\n\n" +
            "Exported " + snapshot.exportedUtc + ". This snapshot contains every saved experiment's settings, notes, match summaries and metrics. " +
            "Raw state/action streams remain in each experiment folder to avoid an enormous notebook. " +
            "No experiments or training results are fabricated. Empty sections remain explicit. " +
            "Run cells in order; charts require matplotlib. Narrative conclusions require review.\n\n" +
            "The project records human-versus-scripted fights and supports PPO self-play smoke and terminal-only baseline runs. " +
            "Player adaptation is not implemented. Smoke-test exports are connection evidence, not proof of combat strength.");
        string payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonUtility.ToJson(snapshot)));
        Code("import base64, json, math, statistics\n" +
            "data = json.loads(base64.b64decode('" + payload + "').decode('utf-8'))\n" +
            "runs = data['runs']\nprint(f'{len(runs)} recorded experiments')\n");
        Markdown("## 1. Problem understanding\n\n" +
            "Goal: develop a strong combat policy through pure self-play, then adapt it to one player's habits using recorded fights. " +
            "Initial target: at least 90% wins in 200 matches against the fixed Baseline Bot, with varied starts and both sides. " +
            "Human adaptation target: more than 50% AI wins in the last 10 completed matches (at least 6/10). " +
            "This small rolling window is a gameplay target, not statistical proof.\n\n" +
            "Research questions: Which reward design improves held-out combat performance? Which algorithm and parameters " +
            "give the best result within the available budget? Does loss-triggered learning improve performance against the player?");
        Markdown("## 2. Analytic approach\n\n" +
            "Combat is a sequential decision task. Compare a learning policy with fixed scripted opponents. " +
            "Separate algorithm choice from network architecture and training parameters. " +
            "No algorithm is declared best in advance. Self-play is the initial phase; player adaptation uses no further self-play. " +
            "Record all human fights, update only after an AI loss, then offer the next fight. Preserve original and adapted checkpoints. " +
            "PPO is the smoke-test implementation, not a proven best algorithm. The player-adaptation method still needs validation.\n\n" +
            "For each decision record: choice → expected benefit → alternative → fair test → result → limitation.");
        Markdown("## 3. Data requirements\n\n" +
            "Observations: player-visible structured positions, velocities, facing, HP, heal charges, action states, " +
            "visible dodge readiness and derived distances/angles. No time-remaining observation. " +
            "Structured state abstracts perception; it is not equivalent to raw human vision. " +
            "Exact hidden timers must not leak into the future policy. Actions: movement, aim, light/heavy attack, dodge, heal. " +
            "No artificial reaction delay. Record version, seeds, rewards, opponent, checkpoint and evaluation protocol.");
        Markdown("### Learning-interface verification\n\n" +
            "Scripted checks exercise the actual Academy, observation/action buffers, combat timers, isolated physics and reward accounting. " +
            "They do not train a model or create demonstrations. Reports include code fingerprints and failures. " +
            "Passing validates the tested control/reward path; it does not prove a learned policy is strong or that every training/inference implementation is correct.");
        Markdown("### Combat clock correction (2 December 2026)\n\n" +
            "A repeated 48-case check exposed a mirrored-fight divergence at tick 215. The trace showed one fighter leaving knockback " +
            "while its mirror remained blocked for another tick: float absolute-time rounding changed movement by 0.1 units. " +
            "Combat deadlines now use double precision with a one-microsecond boundary tolerance; baseline attack scheduling uses the same precision. " +
            "The mirror regression repeats healthy and injured fights after an odd tick offset, retaining full traces and the original assertion tolerances. " +
            "Read the reports below for actual pass/fail evidence. Earlier failed reports and model results remain historical evidence. " +
            "This environment correction is not a training improvement or proof of policy strength. Re-evaluate frozen checkpoints under the corrected environment before further training comparisons.");
        Code("checks=data.get('interfaceChecks',[])\n" +
            "if not checks: print('No saved Unity interface checks.')\n" +
            "for check in checks:\n" +
            "    cases=check.get('cases',[])\n" +
            "    print(check.get('reportId'),check['state'],'| passed',sum(c['passed'] for c in cases),'/',len(cases),'| assertions',check['assertions'])\n" +
            "    print('UTC:',check['startedUtc'],'| Unity:',check['unityVersion'],'| agent hash:',check.get('agentHash'))\n" +
            "    print('Scope:',check['scope'])\n" +
            "    if check.get('error'): print('RUN ERROR:',check['error'])\n" +
            "    for case in cases:\n" +
            "        if not case['passed']: print('FAILED:',case['name'],case['error'])\n");
        Markdown("### Python training-pipeline audit\n\n" +
            "Short instrumented runs compare Unity observations/rewards with Python protobuf and converted buffers, and Python actions with Unity callbacks. " +
            "Read-only hooks inspect PPO weight updates, trajectory routing, historical snapshot membership and frozen-opponent invariance. " +
            "Audit settings are diagnostic, not combat-performance evidence. Missing coverage remains incomplete rather than being counted as a pass.");
        Code("audits=[r for r in runs if r.get('pipelineAuditSummary')]\n" +
            "if not audits: print('No completed Python pipeline audit reports.')\n" +
            "for run in audits:\n" +
            "    audit=json.loads(run['pipelineAuditSummary'])\n" +
            "    print('PIPELINE AUDIT:',run['settings']['id'],audit['state'])\n" +
            "    print('Scope:',audit.get('scope'))\n" +
            "    print('Checks:',json.dumps(audit.get('checks',{}),indent=2))\n" +
            "    print('Transport:',json.dumps(audit.get('transport',{}),indent=2))\n" +
            "    print('Training events:',json.dumps(audit.get('counts',{}),indent=2))\n" +
            "    print('Failures:',audit.get('failures',[]))\n");
        Markdown("## 4. Data collection\n\n" +
            "Gameplay recorder: accepted combat actions and resolved combat events, one state frame per fixed tick, " +
            "and a summary for every completed or aborted match. State/action files use match IDs. " +
            "Human matches are untimed; restarting or leaving marks a match aborted. " +
            "Self-play timeouts penalize both fighters; double knockouts count as wins for both and are also reported separately. " +
            "Recorded gameplay is not yet a complete trainer transition/reward dataset. " +
            "A process crash can leave state files without a summary; these are not counted as completed games.");
        Code("for run in runs:\n" +
            "    s = run['settings']\n" +
            "    print('\\nExperiment:', s['id'], '|', s.get('mode'))\n" +
            "    if run.get('initializationSummary'): print('Parent checkpoint initialization:',run['initializationSummary'])\n" +
            "    if run.get('resumeSummary'): print('Copied resume state and provenance:',run['resumeSummary'])\n" +
            "    print(json.dumps(s, indent=2))\n" +
            "    print('Match records:', len(run['matches']), '| Metric records:', len(run['metrics']))\n" +
            "if not runs:\n    print('No experiments recorded yet.')\n");
        Code("for run in runs:\n" +
            "    episodes=run.get('trainingEpisodes',[]) or []\n" +
            "    if run['settings'].get('mode') not in ('self-play-smoke','self-play-terminal-baseline','self-play-throughput','self-play-varied-angles','self-play-damage-rewards'):\n        continue\n" +
            "    print('\\nSELF-PLAY RUN:',run['settings']['id'], '|',run['settings']['mode'])\n" +
            "    print('Trainer:',json.dumps(run.get('trainingStatus',{}),indent=2))\n" +
            "    print('Actual trainer configuration:', run.get('trainerConfiguration') or 'Not recorded')\n" +
            "    print('Python versions:', run.get('pythonVersions') or 'Not recorded')\n" +
            "    print('Completed episodes:',len(episodes))\n" +
            "    if episodes:\n" +
            "        print('Timeouts:',sum(e['outcome']=='TimeoutBothLose' for e in episodes))\n" +
            "        print('Double knockouts:',sum(e['outcome']=='DoubleKnockoutBothWin' for e in episodes))\n" +
            "        print('Mean hits per episode:',statistics.mean(e['team0Hits']+e['team1Hits'] for e in episodes))\n" +
            "        print('Mean terminal rewards:',statistics.mean(e['team0Reward'] for e in episodes),statistics.mean(e['team1Reward'] for e in episodes))\n" +
            "        for component in ('DamageReward','DodgeReward','FacingReward','MissReward','ApproachReward','TotalReward'):\n" +
            "            keys=['team'+str(t)+component for t in (0,1)]\n" +
            "            recorded=component not in ('DodgeReward','FacingReward') or all(e.get('guidanceRewardsRecorded',False) for e in episodes)\n" +
            "            if component=='MissReward': recorded=all(e.get('missRewardsRecorded',False) for e in episodes)\n" +
            "            if component=='ApproachReward': recorded=all(e.get('approachRewardsRecorded',False) for e in episodes)\n" +
            "            if recorded and all(k in e for e in episodes for k in keys):\n" +
            "                print('Mean recorded '+component+':',statistics.mean(e[k] for e in episodes for k in keys))\n" +
            "            else: print(component+': not recorded in this historical dataset')\n" +
            "print('A smoke test verifies the pipeline; it does not establish baseline-bot performance.')\n");
        Markdown("### Dodge exposure and cooldown response\n\nRead-only counters separate accepted dodges, dodges during a geometrically valid incoming strike within .12s, actual invulnerability blocks, backward-dodging ticks and accepted attacks against ready/cooling opponents. A reactive label is temporal/geometric coincidence, not intent or proof of success. Movement can evade a strike without an invulnerability block. Tick counts are correlated; completed training episodes omit partial/reset episodes. Historical missing counters are not zeros. Structured readiness is already visible to the policy; a sensitivity probe alone is not gameplay competence.");
        Code("def dodge_totals(rows):\n" +
            "    keys=('dodges','reactiveDodges','invulnerableBlocks','ticks','readyThreatTicks','dodgingTicks','backwardDodgeTicks','lightReady','heavyReady','lightCooling','heavyCooling')\n" +
            "    return {k:sum(d.get(k,0) for d in rows) for k in keys}\n" +
            "for run in runs:\n" +
            "    episodes=[e for e in run.get('trainingEpisodes',[]) if e.get('dodgeDiagnosticsRecorded',False)]\n" +
            "    if episodes:\n" +
            "        print('SELF-PLAY DODGES',run['settings']['id'],'completed episodes',len(episodes))\n" +
            "        for team in (0,1): print('team',team,dodge_totals([e['team'+str(team)+'Dodge'] for e in episodes]))\n" +
            "    for ev in run.get('evaluations',[]):\n" +
            "        matches=[m for m in ev.get('matches',[]) if m.get('dodgeDiagnosticsRecorded',False)]\n" +
            "        if matches:\n" +
            "            print('FROZEN DODGES',ev['protocol']['evaluationId'],'matches',len(matches))\n" +
            "            for side in ('policy','baseline'): print(side,dodge_totals([m[side+'Dodge'] for m in matches]))\n");
        Markdown("### Parallel-arena throughput\n\n" +
            "Arenas share the learning policy but use separate local 2D physics scenes. " +
            "Trainer steps are aggregated across the learning team; the target is total steps, not steps per arena. " +
            "Compare fresh throughput runs at 1, 4, 8 and 16 arenas using the same 100,000-step target and seed. " +
            "Overall steps/second includes startup and export. Repeat timings before selecting a count. " +
            "The team-switch interval is 4000 × arena count to allow complete episodes before global resets. " +
            "Save/swap intervals, network, rewards and batch/buffer stay fixed. This is a throughput experiment, " +
            "not an otherwise identical learning-trajectory comparison. New runs also disable arena rendering and use " +
            "local physics at every count; benchmark against a fresh one-arena run, not historical timings.");
        Code("for run in runs:\n" +
            "    if run['settings'].get('mode') != 'self-play-throughput':\n        continue\n" +
            "    s=run['settings']; status=run.get('trainingStatus') or {}\n" +
            "    seconds=status.get('elapsedSeconds',0); steps=status.get('steps',0)\n" +
            "    print(s['id'],'| arenas',s['parallelArenas'],'| seed',s['seed'],\n" +
            "          '| target',s['targetSteps'],'| status',status.get('state'),\n" +
            "          '| steps/s',round(steps/seconds,1) if seconds else None,\n" +
            "          '| seconds',round(seconds,1),'| backend',s.get('simulationBackend','unrecorded'))\n" +
            "print('Only compare completed runs with matched targets, seeds and backend versions. Speedup is not presumed.')\n");
        Code("import matplotlib.pyplot as plt\n" +
            "from collections import defaultdict\n" +
            "groups=defaultdict(lambda: defaultdict(list))\n" +
            "for run in runs:\n" +
            "    s=run['settings']; status=run.get('trainingStatus') or {}\n" +
            "    if s.get('mode')!='self-play-throughput' or status.get('state')!='completed':\n        continue\n" +
            "    seconds=status.get('elapsedSeconds',0)\n" +
            "    if seconds>0:\n" +
            "        key=(s['seed'],s['targetSteps'],s.get('simulationBackend'),s.get('codeRevision'))\n" +
            "        groups[key][s['parallelArenas']].append(status['steps']/seconds)\n" +
            "for key, counts in groups.items():\n" +
            "    x=sorted(counts); y=[statistics.median(counts[n]) for n in x]\n" +
            "    fig,ax=plt.subplots(figsize=(8,4))\n" +
            "    ax.bar([str(n) for n in x],y,color='#168577')\n" +
            "    ax.set(xlabel='Simultaneous arenas',ylabel='Overall trainer steps/second',title=f'Throughput | seed {key[0]} | target {key[1]}')\n" +
            "    for i,value in enumerate(y):\n        ax.text(i,value,f'{value:.1f}',ha='center',va='bottom')\n" +
            "    ax.margins(y=.15); fig.tight_layout(); plt.show()\n" +
            "    print('Timing repetitions per count:',{n:len(counts[n]) for n in x})\n");
        Markdown("## 5. Data understanding\n\n" +
            "Inspect completed/aborted counts, damage, healing, attack frequency, cancellations and simultaneous knockouts. " +
            "Damage counts actual HP removed, including repeated damage after healing. Restored HP excludes overhealing. " +
            "A started attack is not necessarily a resolved swing or a hit. Do not label scripted-bot matches as learned-policy evaluations.");
        Code("def completed(run):\n" +
            "    return [m for m in run['matches'] if m['status'] == 'completed']\n\n" +
            "for run in runs:\n" +
            "    matches = completed(run)\n" +
            "    print('\\n', run['settings']['id'], '| completed', len(matches), '| other', len(run['matches'])-len(matches))\n" +
            "    for opponent in sorted({m['opponent'] for m in matches}):\n" +
            "        group = [m for m in matches if m['opponent'] == opponent]\n" +
            "        print(opponent, '| human wins', sum(m['humanWin'] for m in group),\n" +
            "              '| bot wins', sum(m['opponentWin'] for m in group),\n" +
            "              '| double KO', sum(m['outcome']=='DoubleKnockout' for m in group))\n" +
            "        for key in ('damageDealt','damageTaken','hpHealed','lightAttacks','heavyAttacks','dodges','attacksDodged'):\n" +
            "            print(key, '| human', round(statistics.mean(m['human'][key] for m in group),2),\n" +
            "                  '| bot', round(statistics.mean(m['bot'][key] for m in group),2))\n");
        Code("import matplotlib.pyplot as plt\n" +
            "for run in runs:\n" +
            "    matches=completed(run)\n" +
            "    for opponent in sorted({m['opponent'] for m in matches}):\n" +
            "        group=[m for m in matches if m['opponent']==opponent]\n" +
            "        x=list(range(1,len(group)+1))\n" +
            "        fig, axes=plt.subplots(1,2,figsize=(12,4))\n" +
            "        axes[0].plot(x,[m['humanHp'] for m in group],label='Human')\n" +
            "        axes[0].plot(x,[m['opponentHp'] for m in group],label='Scripted bot')\n" +
            "        axes[0].set(title='Remaining HP',ylabel='HP')\n" +
            "        axes[1].plot(x,[m['human']['damageDealt'] for m in group],label='Human')\n" +
            "        axes[1].plot(x,[m['bot']['damageDealt'] for m in group],label='Scripted bot')\n" +
            "        axes[1].set(title='Actual damage dealt',ylabel='HP removed')\n" +
            "        for ax in axes:\n" +
            "            ax.set_xlabel('Completed match'); ax.legend(); ax.grid(alpha=.25)\n" +
            "        fig.suptitle(run['settings']['id']+' | '+opponent)\n" +
            "        fig.tight_layout(); plt.show()\n");
        Markdown("## 6. Data preparation\n\n" +
            "Exclude aborted/error records from win rates, preserve them for diagnostics. Group comparisons by opponent, mode and checkpoint. " +
            "Before training: validate observation ranges and reset behavior; define scaling and relative coordinates. " +
            "Separate training, validation and final held-out scenario seeds; do not normalize using final-test data. " +
            "Do not treat adjacent frames as independent matches or split them randomly across training and test sets. " +
            "Do not compare raw returns across different reward functions as if they measure the same objective.");
        Markdown("## 7. Modeling and experiments\n\n" +
            "Planned progression: validate environment/actions → minimal self-play smoke test → terminal-only reward baseline → " +
            "damage shaping comparison → selected extra shaping ablations → parameter experiments → final held-out evaluation → " +
            "player adaptation. Smoke and longer terminal-only baseline runs are implemented; completion must be established from recorded status. " +
            "Use matched budgets and independent training seeds for promising configurations. Record steps and wall-clock time. " +
            "Draft settings document proposals. Training preset buttons save their actual fixed configurations separately; neither changes practice gameplay.");
        Code("for run in runs:\n" +
            "    s=run['settings']\n" +
            "    print('\\nExperiment:', s['id'])\n" +
            "    for key in ('hypothesis','reasoning','conclusion'):\n" +
            "        print(key.upper()+':', s.get(key) or 'Not documented yet')\n");
        Code("import matplotlib.pyplot as plt\n" +
            "names = sorted({p['metric'] for r in runs for p in r['metrics']})\n" +
            "for name in names:\n" +
            "    fig, ax = plt.subplots(figsize=(10, 3))\n" +
            "    for run in runs:\n" +
            "        points=sorted((p['step'],p['value']) for p in run['metrics'] if p['metric']==name and math.isfinite(p['value']))\n" +
            "        if points:\n" +
            "            x,y=zip(*points); ax.plot(x,y,label=run['settings']['id'])\n" +
            "    ax.set(title=name, xlabel='Environment steps', ylabel='Recorded value')\n" +
            "    ax.grid(alpha=.25); ax.legend(); fig.tight_layout(); plt.show()\n" +
            "if not names:\n    print('No training metrics yet; no learning curves can be inferred.')\n");
        Markdown("## 8. Evaluation\n\n" +
            "Use the fixed Baseline Bot with varied starting positions and both sides, reserve final test scenarios and report match counts. " +
            "Report wins/losses, double knockouts, damage, HP remaining and uncertainty. A 90% observed win rate is not " +
            "proof that the true win probability is at least 90%. During adaptation, do not gate updates on baseline evaluation " +
            "(user choice); retain checkpoints for later comparisons. Rolling player win rates can also change because the human improves. " +
            "The dashboard can evaluate frozen policies with learning disabled; saved results appear below. " +
            "Validation uses 100 seeded scenarios with both sides and a 60s cap. Reports identify deterministic or sampled Burst CPU inference; sampled-action runs are diagnostics. " +
            "Timeouts are non-wins; double knockouts count as wins for both under the game rule and are also reported separately. " +
            "The cap differs from 15s training episodes and must stay fixed across model comparisons. " +
            "Reserve a separate final test set after tuning.");
        Code("from collections import defaultdict\nimport random\n" +
            "evaluations=[(run['settings']['id'], ev) for run in runs for ev in (run.get('evaluations') or [])]\n" +
            "for run_id,ev in evaluations:\n" +
            "    protocol=ev['protocol']; summary=ev['summary']; games=ev['matches']\n" +
            "    print('\\nFROZEN EVALUATION:',run_id, protocol['evaluationId'])\n" +
            "    print(json.dumps(protocol,indent=2))\n" +
            "    print('Status:',summary['state'],'| matches:',len(games),'/',protocol['matchCount'],'| mode:',protocol['inference'],'| opponent:',protocol.get('opponent','Baseline Bot'),'| purpose:',protocol['purpose'],'| inference seed:',protocol.get('inferenceSeed','legacy default'))\n" +
            "    if not games:\n        print('No completed matches.'); continue\n" +
            "    win=lambda m: m['outcome'] in ('PolicyWin','DoubleKnockoutBothWin')\n" +
            "    print('Outcomes:',{name:sum(m['outcome']==name for m in games) for name in ('PolicyWin','BaselineWin','DoubleKnockoutBothWin','Timeout')})\n" +
            "    print('Game-rule win rate:',sum(win(m) for m in games)/len(games))\n" +
            "    print('Clean win rate:',sum(m['outcome']=='PolicyWin' for m in games)/len(games))\n" +
            "    for key in ('damageDealt','damageTaken','hpHealed','hits','lightAttacks','heavyAttacks','dodges','attacksDodged','healsCancelled'):\n" +
            "        print(key,'| model',round(statistics.mean(m['policy'][key] for m in games),2),\n" +
            "              '| opponent',round(statistics.mean(m['baseline'][key] for m in games),2))\n" +
            "    print('Mean HP left:',statistics.mean(m['policyHp'] for m in games),statistics.mean(m['baselineHp'] for m in games))\n" +
            "    print('Mean duration:',statistics.mean(m['seconds'] for m in games))\n" +
            "    for left in (True,False):\n" +
            "        subset=[m for m in games if m['policyOnLeft']==left]\n" +
            "        if subset: print('Model on', 'left' if left else 'right', '| games',len(subset),'| wins',sum(win(m) for m in subset))\n" +
            "    pairs=defaultdict(list)\n" +
            "    for m in games: pairs[m['pairIndex']].append(m)\n" +
            "    if protocol.get('purpose')=='validation' and protocol.get('opponentMode','baseline')=='baseline' and protocol.get('opponent','Baseline Bot')=='Baseline Bot' and summary['state']=='completed' and len(games)==200:\n" +
            "        print('Observed 90% target met:',summary['observedTargetMet'])\n" +
            "        paired=[statistics.mean(win(m) for m in pair) for pair in pairs.values() if len(pair)==2]\n" +
            "        if len(paired)>1:\n" +
            "            rng=random.Random(9931)\n" +
            "            samples=sorted(statistics.mean(rng.choices(paired,k=len(paired))) for _ in range(2000))\n" +
            "            print('Descriptive 95% paired-bootstrap interval:',(samples[49],samples[1949]))\n" +
            "    else: print('Diagnostic or partial report: no validation target claim; compare matching checkpoints and scenarios.')\n" +
            "if not evaluations: print('No frozen-policy evaluations recorded yet.')\n" +
            "print('Bootstrap resamples scenario pairs, not individual correlated side-swapped matches. It does not prove generalization; all-win samples can yield a degenerate interval.')\n");
        Code("import matplotlib.pyplot as plt\n" +
            "for run_id,ev in evaluations:\n" +
            "    games=ev['matches']; p=ev['protocol']\n" +
            "    if not games: continue\n" +
            "    fig,axes=plt.subplots(1,3,figsize=(14,4))\n" +
            "    names=('PolicyWin','BaselineWin','DoubleKnockoutBothWin','Timeout')\n" +
            "    axes[0].bar(('Clean win','Bot win','Double KO','Timeout'),[sum(m['outcome']==n for m in games) for n in names])\n" +
            "    axes[0].set(title='Match outcomes',ylabel='Count')\n" +
            "    axes[1].bar(('Model',p.get('opponent','Baseline Bot')),[statistics.mean(m[side]['damageDealt'] for m in games) for side in ('policy','baseline')])\n" +
            "    axes[1].set(title='Mean damage dealt',ylabel='HP removed')\n" +
            "    axes[2].bar(('Model',p.get('opponent','Baseline Bot')),[statistics.mean(m[key] for m in games) for key in ('policyHp','baselineHp')])\n" +
            "    axes[2].set(title='Mean remaining HP',ylabel='HP')\n" +
            "    fig.suptitle(p['evaluationId']+' | '+ev['summary']['state']+' | '+str(len(games))+'/'+str(p['matchCount'])+' | model '+p['checkpointSha256'][:12])\n" +
            "    fig.tight_layout(); plt.show()\n");
        Markdown("### Frozen-policy action diagnosis\n\n" +
            "Held-command shares sample physics ticks after the first reset tick, not accepted attacks or independent decisions. " +
            "Toward/away use the dot product of requested movement with opponent direction (threshold +/-0.1); lateral motion may fit neither. " +
            "Facing means within 30 degrees. Max attack reach does not establish that the chosen attack can hit. " +
            "Raw per-swing geometry and cancellation traces remain beside each evaluation as attacks.jsonl. Compare deterministic and sampled modes separately.");
        Code("action_diagnostics=[]\n" +
            "for run_id,ev in evaluations:\n" +
            "    games=[m for m in ev['matches'] if (m.get('actionDiagnostics') or {}).get('ticks',0)>0]\n" +
            "    if not games: continue\n" +
            "    ticks=sum(m['actionDiagnostics']['ticks'] for m in games)\n" +
            "    pct=lambda key:100*sum(m['actionDiagnostics'].get(key,0) for m in games)/ticks\n" +
            "    row={'runId':run_id,'evaluationId':ev['protocol']['evaluationId'],'mode':ev['protocol']['inference'],'state':ev['summary']['state'],'matches':len(games),'wins':sum(m['outcome']=='PolicyWin' for m in games)}\n" +
            "    for name in ('idle','light','heavy','dodge','heal','toward','away','still','nearWall','inReach','facing'): row[name+'Percent']=pct(name+'Ticks')\n" +
            "    row['acceptedAttacks']=sum(m['policy']['lightAttacks']+m['policy']['heavyAttacks'] for m in games)\n" +
            "    row['hits']=sum(m['policy']['hits'] for m in games)\n" +
            "    row['hitPercent']=100*row['hits']/row['acceptedAttacks'] if row['acceptedAttacks'] else None\n" +
            "    action_diagnostics.append(row)\n" +
            "    print(row)\n" +
            "if not action_diagnostics: print('No tick-level action diagnostics recorded yet.')\n");
        Code("for run in runs:\n" +
            "    matches=completed(run)\n" +
            "    for opponent in sorted({m['opponent'] for m in matches}):\n" +
            "        group=[m for m in matches if m['opponent']==opponent]\n" +
            "        n=len(group); wins=sum(m['opponentWin'] for m in group); p=wins/n; z=1.96\n" +
            "        center=(p+z*z/(2*n))/(1+z*z/n)\n" +
            "        half=z*math.sqrt(p*(1-p)/n+z*z/(4*n*n))/(1+z*z/n)\n" +
            "        print(run['settings']['id'], opponent, 'SCRIPTED bot win rate:', f'{p:.1%}',\n" +
            "              'approx. 95% Wilson interval:', (round(center-half,3), round(center+half,3)),\n" +
            "              '| human mean HP', round(statistics.mean(m['humanHp'] for m in group),1),\n" +
            "              '| bot mean HP', round(statistics.mean(m['opponentHp'] for m in group),1))\n" +
            "        recent=group[-10:]\n" +
            "        print('Last',len(recent),'scripted-bot fights:',sum(m['opponentWin'] for m in recent),'bot wins')\n" +
            "print('Intervals assume independent comparable matches; repeated human fights may violate that assumption.')\n");
        Markdown("## 9. Deployment\n\n" +
            "Current deployment: playable scripted duel, Unity dashboard, telemetry, notebook export and Editor-based self-play smoke test. " +
            "Future deployment: preserve original learned policy, version adaptations, record checkpoint provenance for every match, " +
            "train only after AI losses and present the rematch after the update. Frozen-model evaluation playback is implemented; human play against the model and player adaptation are not implemented yet.");
        Markdown("## 10. Reflection, conclusions and limitations\n\n" +
            "Review experiment notes above before writing final conclusions. Best means best among tested configurations under the stated budget. " +
            "Do not infer learning from a single win. Possible confounds include random seeds, unequal training budgets, opponent overfitting, " +
            "human improvement, reward exploitation and selection on validation results. " +
            "Human play is untimed; an inactive match may never finish. Recording uses disk space per fixed tick. " +
            "Open questions: adaptation algorithm, sample efficiency from few human matches and robustness across seeds.");
        Markdown("## References\n\n" +
            "- Unity ML-Agents overview: https://unity-technologies.github.io/ml-agents/ML-Agents-Overview/\n" +
            "- Unity training configuration: https://unity-technologies.github.io/ml-agents/Training-Configuration-File/\n" +
            "- Empirical Design in Reinforcement Learning: https://www.jmlr.org/papers/v25/23-0183.html\n\n" +
            "Add experiment-specific sources and explain how they support a choice; documentation alone does not establish the best configuration.");

        string notebook = "{\"nbformat\":4,\"nbformat_minor\":5,\"metadata\":{\"kernelspec\":{" +
            "\"display_name\":\"Python 3\",\"language\":\"python\",\"name\":\"python3\"}," +
            "\"language_info\":{\"name\":\"python\"}},\"cells\":[" + string.Join(",", cells) + "]}";
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        ArenaExperimentStore.AtomicWrite(destination, notebook);
        return destination;
    }
}

