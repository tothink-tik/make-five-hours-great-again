# Offline synthetic history under build, no production account or prompts.
import os,sys,pathlib,json,time,uuid,datetime,subprocess as sp,threading
base=pathlib.Path.cwd().resolve()
home=base/'build'/('empty-probe-'+uuid.uuid4().hex[:7]);home.mkdir()
env=dict(os.environ,CODEX_HOME=str(home),CODEX_SQLITE_HOME=str(home))
for key in ['OPENAI_API_KEY','CODEX_API_KEY','OPENAI_BASE_URL']:env.pop(key,None)
workspace=home/'empty';workspace.mkdir()
now=int(time.time())-300
dt=datetime.datetime.fromtimestamp(now,datetime.timezone.utc)
tid=str(uuid.uuid4());turn=str(uuid.uuid4())
events=[]
def record(name,value,n):
    events.append(json.dumps({'timestamp':(dt+datetime.timedelta(seconds=n)).strftime('%Y-%m-%dT%H:%M:%S.000Z'),'type':name,'payload':value},ensure_ascii=False))
record('session_meta',{'id':tid,'timestamp':dt.strftime('%Y-%m-%dT%H:%M:%S.000Z'),'cwd':str(workspace),'originator':'offline_fixture','cli_version':'0.156.1','source':'cli','model_provider':'openai'},0)
record('event_msg',{'type':'task_started','turn_id':turn,'started_at':now+1,'model_context_window':250000,'collaboration_mode_kind':'default'},1)
record('event_msg',{'type':'user_message','message':'synthetic test task','images':[],'local_images':[],'text_elements':[]},2)
record('response_item',{'type':'message','role':'user','content':[{'type':'input_text','text':'synthetic test task'}]},3)
record('event_msg',{'type':'error','message':'Fixture stop','codex_error_info':sys.argv[1] if len(sys.argv)>1 else 'usage_limit_exceeded'},4)
if len(sys.argv)>2:record('event_msg',{'type':'task_complete','turn_id':turn,'completed_at':now+5,'last_agent_message':None,'error':{'message':'Fixture error','codex_error_info':sys.argv[1]}},5)
folder=home/'sessions'/dt.strftime('%Y/%m/%d');folder.mkdir(parents=True)
file=folder/('rollout-'+dt.strftime('%Y-%m-%dT%H-%M-%S')+'-'+tid+'.jsonl');file.write_text('\n'.join(events)+'\n',encoding='utf8')
p=sp.Popen(['codex.exe','app-server'],env=env,cwd=workspace,stdin=sp.PIPE,stdout=sp.PIPE,stderr=sp.DEVNULL,creationflags=sp.CREATE_NO_WINDOW)
timer=threading.Timer(45,lambda:p.kill());timer.start()
def rpc(i,m,params):
    req={'method':m,'params':params}
    if i:req["id"]=i
    p.stdin.write((json.dumps(req)+'\n').encode());p.stdin.flush()
    if not i:return
    for line in p.stdout:
        x=json.loads(line)
        if x.get('id')!=i:continue
        if 'error' in x:print('error',m,x['error'].get('code'),x['error']['message'][:130]);return {}
        return x.get('result') or {}
    raise RuntimeError('no reply')
try:
    rpc(1,'initialize',{'clientInfo':{'name':'autopilot_test','title':'Fixture Test','version':'1.3.2'}})
    rpc(0,'initialized',{})
    rows=rpc(2,'thread/list',{'limit':10,'archived':False,'useStateDbOnly':False,'sortKey':'updated_at'}).get('data',[])
    print('listed',len(rows),'synthetic folder',home.name)
    for row in rows:
        if row['id']==tid:print('list status',row.get('status'),row.get('cwd'),row.get('modelProvider'))
    def last(i):
        rows=rpc(i,'thread/turns/list',{'threadId':tid,'limit':1,'itemsView':'notLoaded','sortDirection':'desc'}).get('data',[])
        for row in rows:print('last',row.get('status'),row.get('error'),row.get('completedAt'),row.get('id')==turn)
    th=rpc(3,'thread/read',{'threadId':tid,'includeTurns':False}).get('thread',{});print('before status',th.get('status'))
    last(4)
    r=rpc(5,'thread/resume',{'threadId':tid,'excludeTurns':True,'cwd':str(workspace)})
    print('resume result',r.get('thread',{}).get('status'),r.get('sandbox',{}).get('type'),r.get('cwd'),r.get('modelProvider'))
    last(6)
finally:
    p.stdin.close()
    try:p.wait(timeout=3)
    except sp.TimeoutExpired:p.kill()
    timer.cancel()
