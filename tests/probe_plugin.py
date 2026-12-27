"""Optional developer test against an isolated home only. Does not create or prompt a real thread."""
import sys,os,json,subprocess as sp,threading,pathlib
base=pathlib.Path.cwd().resolve()
home=pathlib.Path(sys.argv[1]).resolve()
assert base/'build' in home.parents
assert (home/'plugins'/'cache'/'autopilot-local').is_dir()
assert not (home/'auth.json').exists()
env=dict(os.environ,CODEX_HOME=str(home),CODEX_SQLITE_HOME=str(home))
for val in ['OPENAI_API_KEY','CODEX_API_KEY','OPENAI_BASE_URL']:env.pop(val,None)
p=sp.Popen(['codex.exe','app-server'],env=env,stdin=sp.PIPE,stdout=sp.PIPE,stderr=sp.DEVNULL,creationflags=sp.CREATE_NO_WINDOW)
t=threading.Timer(40,lambda:p.kill());t.start()
def rpc(seq,m,params):
    req={'method':m,'params':params}
    if seq:req['id']=seq
    p.stdin.write((json.dumps(req)+'\n').encode())
    p.stdin.flush()
    if not seq:return
    for line in p.stdout:
        msg=json.loads(line)
        if msg.get('id')!=seq:continue
        if 'error' in msg: raise RuntimeError(m,msg['error'].get('code'))
        return msg['result']
    raise RuntimeError('no response')
try:
    rpc(1,'initialize',{'clientInfo':{'name':'test_autopilot','title':'Smoke Test','version':'1.4.2'}})
    rpc(0,'initialized',{})
    market=home.parent/'market'/'.agents'/'plugins'/'marketplace.json'
    if market.exists():
        try:
            parsed=rpc(8,'plugin/read',{'marketplacePath':str(market),'pluginName':'codex-autopilot'})
            print('Declared servers:',parsed['plugin']['mcpServers'])
        except Exception as e:print('Cannot read plugin',e)
    thread=rpc(9,'thread/start',{'ephemeral':True,'sandbox':'read-only','approvalPolicy':'never'})['thread']
    results=rpc(2,'mcpServerStatus/list',{'limit':80,'threadId':thread['id']})
    status=[entry for entry in results['data'] if 'autopilot' in str(entry.get('name','')) or 'autopilot' in str(entry.get('pluginId',''))]
    print('Local plugin status entries:',len(status))
    for item in status:
        print('Plugin:',item.get('pluginId'),'status:',item.get('runtimeStatus'),'tools:',list(item['tools'].keys()),'error:',item.get('toolsError'))
    names=[tool for entry in status for tool in entry['tools']]
    assert {'codex_quota','codex_interrupted_tasks','codex_open_autopilot'}<=set(names)
finally:
    p.stdin.close()
    try:p.wait(timeout=3)
    except sp.TimeoutExpired:p.kill()
    t.cancel()
