"""Local deterministic classifier; no external service or note content logging."""
import re

CATEGORIES = ("账户与安全","云算力与运营商","OPV光伏与新能源","开发与服务器","AI与知识管理","财务与经营","教育与家庭","个人与生活","项目与待办","通用资料","待分类","联系地址","生活采购","家庭亲友","影视娱乐","健康医疗","工作业务")
RULES = (
("密码","password","api key","apikey","token","密钥","验证码","登录凭证","secret","credential","账号密码","private key","授权码"),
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
def classify(title, body, source="DeskNotes"):
    raw=body or ""
    title=(title or "").lower()
    body=raw.lower()
    best=0
    idx=10
    for i, terms in enumerate(RULES):
        score=sum(4*(t in title)+(t in body) for t in terms)
        if i==0 and score:
            return CATEGORIES[0]
        if score>best:
            best,idx=score,i
    original=""
    if source=="Obsidian" and raw.startswith("---"):
        if re.search(r"(?im)^sensitive:[ \t]*true[ \t]*\r?$",raw):
            return CATEGORIES[0]
        m=re.search(r"(?m)^category:[ \t]*([^\r\n]+)",raw)
        if m:
            original=m.group(1).strip().strip("\"'")
    if original in ("联系地址","生活采购","家庭亲友","影视娱乐","健康医疗"):
        return original
    if original=="日常杂记" and (idx==10 or best<3):
        return "个人与生活"
    if original=="工作业务" and (idx==10 or best<3):
        return "工作业务"
    return CATEGORIES[idx]
