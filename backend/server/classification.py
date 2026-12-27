"""Local deterministic classifier; no external service or note content logging."""
import re

CATEGORIES = ("账户与安全","云算力与运营商","OPV光伏与新能源","开发与服务器","AI与知识管理","财务与经营","教育与家庭","个人与生活","项目与待办","通用资料","待分类","联系地址","生活采购","家庭亲友","影视娱乐","健康医疗","工作业务")
RULES = (
("密码","password","api key","apikey","token","密钥","验证码","登录凭证","secret","credential","账号密码","private key","授权码","银行账号","银行账户","银行开户","基本存款账户","银行卡","账户信息","银行卡号","访问令牌","access token","access_token","accesskey","api_key","appsecret","app_secret","客户端密钥","secret key"),
("云算力","移动","运营商","网吧","电竞","电信","联通","机柜","带宽","路数","算力"),
("opv","钙钛矿","光伏","太阳能","薄膜","弱光"),
("服务器","阿里云","nginx","docker","git","github","codex","python","脚本","数据库","代码","部署","windows","linux","程序","开发"),
("obsidian","hermes","知识库","提示词","rag","llm","ai","模型","智能体","记忆","mcp"),
("合同","账单","报价","财务","发票","收入","利润","支付","成本","采购","预算","回款","销售"),
("学校","老师","学生","作业","学习单","课程","教育","小组","班级"),
("健康","医院","家庭","旅行","生活","运动","购物","日记","体检"),
("待办","todo","计划","任务","进度","会议","项目","事项","安排"),
("教程","文档","资料","说明","指南","参考","笔记","记录"),
)
FRONTMATTER = re.compile(r"\A---[ \t]*\r?\n(?P<body>[\s\S]*?)\r?\n---[ \t]*(?:\r?\n|$)")
MARKER = re.compile(r"(?mi)^sensitive:[ \t]*[\x22\x27]?(true|yes|1)[\x22\x27]?[ \t]*\r?$")
CATEGORY_LINE = re.compile(r"(?m)^(category|categories|分类):[ \t]*([^\r\n]+)")
TOKEN_PREFIX = re.compile(r"(?i)(?<![A-Za-z0-9_])(?:sk-[A-Za-z0-9_-]{16,}|gh[pousr]_[A-Za-z0-9_]{20,}|AKIA[A-Z0-9]{16})")
OPAQUE_LINE = re.compile(r"(?m)^[ \t]*(?:[A-Za-z0-9_.-]+[ \t]*[:=：][ \t]*)?([A-Za-z0-9_-]{24,})(?:[ \t]+[^\r\n]*)?[ \t]*\r?$")

def header(body, source):
    if source=="Obsidian":
        m=FRONTMATTER.match(body or "")
        if m:
            return m.group('body')
    return ""

def is_sensitive(title, body, source="DeskNotes"):
    title=title or ""
    body=body or ""
    lower_title,lower_body=title.lower(),body.lower()
    if any(t in lower_title or t in lower_body for t in RULES[0]):
        return True
    if MARKER.search(header(body,source)):
        return True
    for content in (title,body):
        if TOKEN_PREFIX.search(content):
            return True
        for m in OPAQUE_LINE.finditer(content):
            value=m.group(1)
            if re.search(r"[A-Za-z]",value) and re.search(r"[0-9]",value):
                return True
    return False

def classify(title, body, source="DeskNotes"):
    if is_sensitive(title,body,source):
        return CATEGORIES[0]
    raw=body or ""
    title=(title or "").lower()
    body=raw.lower()
    best=0
    idx=10
    for i, terms in enumerate(RULES):
        score=sum(4*(t in title)+(t in body) for t in terms)
        if score>best:
            best,idx=score,i
    original=""
    match=CATEGORY_LINE.search(header(raw,source))
    if match:
        original=match.group(2).strip().strip(chr(34)+chr(39))
    if original in ("联系地址","生活采购","家庭亲友","影视娱乐","健康医疗"):
        return original
    if original=="日常杂记" and (idx==10 or best<3):
        return "个人与生活"
    if original=="工作业务" and (idx==10 or best<3):
        return "工作业务"
    return CATEGORIES[idx]
