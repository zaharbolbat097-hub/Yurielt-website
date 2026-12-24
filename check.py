import os,subprocess,tempfile,sqlite3,time,re,urllib.request as u,urllib.parse as url,http.cookiejar,secrets,socket
from pathlib import Path
from html import unescape
root=Path(__file__).resolve().parent/'Yurielt.Web'
with tempfile.TemporaryDirectory() as td:
 with socket.socket() as sock:
  sock.bind(('127.0.0.1',0))
  base='http://127.0.0.1:'+str(sock.getsockname()[1])
 pw=secrets.token_urlsafe(24)
 env={k:v for k,v in os.environ.items() if not k.upper().startswith(('TELEGRAM','ADMIN__','ASPNETCORE_','DOTNET_'))}
 env.update(DataDirectory=td,ASPNETCORE_URLS=base,ASPNETCORE_ENVIRONMENT='Development',Admin__Username='qa',Admin__Password=pw,Telegram__Subscriptions='false',Telegram__BotToken='',DOTNET_USER_SECRETS_FALLBACK_DIR=td,APPDATA=td)
 proc=subprocess.Popen(['dotnet','bin/Debug/net10.0/Yurielt.Web.dll'],cwd=root,env=env,stdout=subprocess.DEVNULL)
 op=u.build_opener(u.ProxyHandler({}),u.HTTPCookieProcessor(http.cookiejar.CookieJar()))
 def get(path,data=None):
  with op.open(base+path,url.urlencode(data).encode() if data else None,timeout=12) as res:return unescape(res.read().decode())
 def post(path,**args):
  args['__RequestVerificationToken']=re.search(r'name="__RequestVerificationToken"[^>]+value="([^"]+)"',get(path))[1]
  return get(path,args)
 def check(name,test):
  if not test:raise AssertionError(name)
  print('OK',name)
 try:
  for i in range(100):
   if proc.poll()!=None:raise RuntimeError('start')
   try:get('/');break
   except u.URLError:time.sleep(.15)
  db=sqlite3.connect(Path(td)/'agency.sqlite3')
  assert db.execute('select count(*) from Listings').fetchone()[0]==0
  for i in range(1,19):
   db.execute("""insert into Listings(Id,Title,Deal,Kind,Status,SettlementId,Address,PriceMinor,Area,Rooms,Floor,Description,UpdatedAt,Revision) values(?,?,?,1,?,(select min(Id) from Settlements),'Гродно',?,?,2,'2','Описание',?,1)""",(i,'Дом '+str(i),2 if i==18 else 1,4 if i==17 else 1,i*1000000 if i!=16 else None,40+i,i))
  db.commit()
  check('Только опубликованные объекты продажи','Найдено 16' in get('/catalog/sale'))
  check('Аренда','Найдено 1' in get('/catalog/rent'))
  a=get('/catalog/sale?min=20000&max=60000&minArea=42&maxArea=46')
  check('Границы цены и площади включены','Найдено 5' in a and all('/object/'+str(i)+'"' in a for i in range(2,7)))
  check('Отбор по площади','Найдено 3' in get('/catalog/sale?minArea=42&maxArea=44'))
  check('Цена не указана','Найдено 15' in get('/catalog/sale?min=1'))
  check('Нет совпадений','Подходящих объектов пока нет' in get('/catalog?min=200000'))
  a=get('/catalog?min=10&max=1&minArea=60&maxArea=40')
  check('Ошибки обоих диапазонов','Минимальная цена' in a and 'Минимальная площадь' in a and 'Найдено' not in a)
  a=get('/catalog/sale?min=10000&maxArea=56&sort=cheap')
  link=next(h for h in re.findall('href="([^"]+)"',a) if 'pageNumber=2' in h)
  check('Фильтры и сортировка на второй странице',all(k in link for k in ['min=10000','maxArea=56','sort=cheap']) and 'Дом 13' in get(link) and 'Дом 12' not in get(link))
  check('Карточка','Дом 1' in get('/object/1'))
  try:get('/object/17');raise AssertionError()
  except u.HTTPError as e:check('Архив закрыт',e.code==404)
  def lead(phone,**extra):return post('/inquiry',**{'Input.Name':'Тест','Input.Phone':phone},**extra)
  lead('12',ListingId=1)
  check('Некорректный телефон',db.execute('select count(*) from Inquiries').fetchone()[0]==0)
  lead('1234567',ListingId=1)
  lead('1234567')
  check('Заявки двух видов',db.execute('select Kind,ListingId,Status from Inquiries order by Id').fetchall()==[(1,1,'Новая'),(2,None,'Новая')])
  check('Защита панели','name="Password"' in get('/admin'))
  post('/admin/login',Username='qa',Password=pw)
  post('/admin/inquiry/1',status='В работе')
  check('Изменение статуса',db.execute('select Status from Inquiries where Id=1').fetchone()[0]=='В работе')
 finally:
  if 'db' in locals():db.close()
  proc.terminate();proc.wait()
