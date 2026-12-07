"""Read-only audit of human telemetry. Never labels legacy telemetry PPO-ready."""
import argparse,collections,hashlib,json,math
from pathlib import Path

STATS={'light':'lightAttacks','heavy':'heavyAttacks','hit':'hits','dodge':'dodges',
       'attack_dodged':'attacksDodged','heal':'healsStarted','heal_cancel':'healsCancelled',
       'attack_cancel':'attacksCancelled'}
AMOUNTS={'hit':'damageDealt','damage':'damageTaken','heal_complete':'hpHealed'}
EXPECTED_SHA='d97c473b2c5076b982d659086029f641656f13bf3c576020aac1bbbf85a93f8b'

def read_lines(path):
    with path.open(encoding='utf8') as stream:
        for line in stream:
            if line.strip():yield json.loads(line)

def digest(path):
    h=hashlib.sha256()
    with path.open('rb') as stream:
        for chunk in iter(lambda:stream.read(1024*1024),b''):h.update(chunk)
    return h.hexdigest()

def audit_match(folder,settings,m):
    errors=[];mid=m['matchId'];state_path=folder/(mid+'-states.jsonl');event_path=folder/(mid+'-events.jsonl')
    result={'runId':settings['id'],'matchId':mid,'status':m['status'],'outcome':m['outcome'],
            'seconds':m['seconds'],'checkpointSha256':m.get('policySha256'),
            'humanHp':m['humanHp'],'botHp':m['opponentHp'],'errors':errors,
            'ppoReady':False,'weightUpdateAuthorizedByThisAudit':False}
    if m.get('context')!='human-vs-frozen-policy':errors.append('Unexpected match context')
    if m.get('policySha256')!=EXPECTED_SHA or settings.get('policySha256')!=m.get('policySha256'):errors.append('Model provenance mismatch')
    if m.get('policyTransform')!='reflect-right-start-v1':errors.append('Unexpected policy transform')
    if not state_path.exists() or not event_path.exists():
        errors.append('Missing state/event stream');result['lossTriggerEligible']=False;return result
    count=0;last=None;first=None;previous_tick=-1;previous_time=-1.;gaps=0;zero_intervals=0
    state_fields=set()
    for frame in read_lines(state_path):
        if first is None:first=frame
        if frame['matchId']!=mid:errors.append('State belongs to another match')
        if frame['tick']!=previous_tick+1:errors.append('Non-contiguous state ticks')
        if frame['seconds']<previous_time-1e-5:errors.append('State time moved backwards')
        if last:
            delta=frame['seconds']-previous_time
            if delta>m['fixedDeltaTime']*1.6:gaps+=1
            if abs(delta)<1e-7:zero_intervals+=1
        for actor in ['human','bot']:
            state_fields.update(frame[actor])
            if not all(not isinstance(v,(int,float)) or math.isfinite(v) for v in frame[actor].values()):errors.append('Non-finite state value')
        count+=1;previous_tick=frame['tick'];previous_time=frame['seconds'];last=frame
    if not first or not last:errors.append('Empty state stream')
    else:
        for actor,prefix,end_field in [('human','human','humanHp'),('bot','opponent','opponentHp')]:
            if last[actor]['hp']!=m[end_field]:errors.append(actor+' final HP mismatch')
            expected=first[actor]['hp']-m[actor]['damageTaken']+m[actor]['hpHealed']
            if expected!=m[end_field]:errors.append(actor+' HP/damage/healing ledger mismatch')
    totals={actor:collections.Counter() for actor in ['human','bot']};event_count=0;previous_time=-1.
    for e in read_lines(event_path):
        if e['matchId']!=mid:errors.append('Event belongs to another match')
        if e['seconds']<previous_time-1e-5:errors.append('Event time moved backwards')
        if e['seconds']>m['seconds']+.021:errors.append('Event after match end')
        previous_time=e['seconds'];event_count+=1
        actor=e['fighter'];action=e['action']
        if actor not in totals:errors.append('Unknown event actor');continue
        if action in STATS:totals[actor][STATS[action]]+=1
        if action in AMOUNTS:totals[actor][AMOUNTS[action]]+=e['amount']
    for actor in totals:
        for key in list(STATS.values())+list(AMOUNTS.values()):
            if totals[actor][key]!=m[actor][key]:errors.append(actor+' event/summary mismatch: '+key)
    result.update(stateFrames=count,events=event_count,stateTimeGaps=gaps,duplicateTimeFrames=zero_intervals,
                  recordedStateFields=sorted(state_fields),streamSha256={'states':digest(state_path),'events':digest(event_path)})
    if m['status']=='completed':
        if m['outcome']=='PlayerWin' and (not m['humanWin'] or m['opponentWin'] or m['opponentHp']!=0):errors.append('Inconsistent AI loss')
    result['telemetryConsistent']=not errors
    result['lossTriggerEligible']=not errors and m['status']=='completed' and m['outcome']=='PlayerWin' and m['humanWin'] and not m['opponentWin']
    result['missingForPPO']=['Exact decision-time 39-value observation and action mask',
        'Sampled raw continuous actions and every requested combat action (including rejected/idle)',
        'Behaviour-policy log probability and value estimate from the matching trainable checkpoint',
        'Explicit action-to-next-state transition IDs and terminal/bootstrap semantics',
        'Per-transition reward components, including facing and new-best approach budgets',
        'On-policy stochastic collection; these matches used deterministic inference']
    return result

def audit(root):
    matches=[];runs=[];parse_errors=[]
    for path in sorted(root.glob('*/settings.json')):
        settings=json.loads(path.read_text(encoding='utf8'))
        if settings.get('trainingProfile')!='human-vs-frozen-policy-v1':continue
        runs.append(settings['id']);summary=path.parent/'matches.jsonl'
        if not summary.exists():continue
        for m in read_lines(summary):
            try:matches.append(audit_match(path.parent,settings,m))
            except (ValueError,KeyError,OSError) as exc:parse_errors.append({'runId':settings['id'],'matchId':m.get('matchId'),'error':str(exc)})
    return {'scope':'Retained human-vs-frozen-policy recordings; read-only audit, no policy updates.',
        'runIds':runs,'matches':matches,'parseErrors':parse_errors,
        'counts':{'matches':len(matches),'completed':sum(m['status']=='completed' for m in matches),
                  'aborted':sum(m['status']=='aborted' for m in matches),
                  'consistent':sum(m.get('telemetryConsistent',False) for m in matches),
                  'completedAiLosses':sum(m['lossTriggerEligible'] for m in matches),'ppoReady':0}}

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--root',type=Path,required=True);p.add_argument('--output',type=Path,required=True);args=p.parse_args()
    report=audit(args.root);args.output.parent.mkdir(parents=True,exist_ok=True)
    args.output.write_text(json.dumps(report,indent=2),encoding='utf8')
    print(json.dumps(report['counts'],indent=2))
    if report['parseErrors'] or any(m['errors'] for m in report['matches']):raise SystemExit(1)

if __name__=='__main__':main()
