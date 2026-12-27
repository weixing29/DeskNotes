using System;
using System.Linq;
using System.Text.RegularExpressions;
namespace DeskNotes {
 internal static class NoteClassifier {
  internal static readonly string[] Categories = {"账户与安全","云算力与运营商","OPV光伏与新能源","开发与服务器","AI与知识管理","财务与经营","教育与家庭","个人与生活","项目与待办","通用资料","待分类","联系地址","生活采购","家庭亲友","影视娱乐","健康医疗","工作业务"};
  private static readonly string[][] Rules = {
   new[]{"密码","password","api key","apikey","token","密钥","验证码","登录凭证","secret","credential","账号密码","private key","授权码"},
   new[]{"云算力","移动","运营商","网吧","电竞","电信","联通","机柜","带宽","路数","算力"},
   new[]{"opv","钙钛矿","光伏","太阳能","薄膜","弱光"},
   new[]{"服务器","阿里云","nginx","docker","git","github","codex","python","脚本","数据库","代码","部署","windows","linux","程序","开发"},
   new[]{"obsidian","hermes","知识库","提示词","rag","llm","ai","模型","智能体","记忆","mcp"},
   new[]{"合同","账单","报价","财务","发票","收入","利润","支付","成本","采购","预算","回款","销售"},
   new[]{"学校","老师","学生","作业","学习单","课程","教育","小组","班级"},
   new[]{"健康","医院","家庭","旅行","生活","运动","购物","日记","体检"},
   new[]{"待办","todo","计划","任务","进度","会议","项目","事项","安排"},
   new[]{"教程","文档","资料","说明","指南","参考","笔记","记录"}
  };
  internal static void Apply(NoteData n) {
   if(n==null || n.Deleted) return;
   if(string.IsNullOrWhiteSpace(n.Source)) n.Source="DeskNotes";
   if(n.CategoryLocked && !string.IsNullOrWhiteSpace(n.Category)) return;
   string title=(n.Title??"").ToLowerInvariant(), body=(n.Text??"").ToLowerInvariant();
   int best=0, idx=10;
   for(int i=0;i<Rules.Length;i++){int score=0;foreach(string term in Rules[i]) {if(title.Contains(term))score+=4;if(body.Contains(term))score++;} if(i==0 && score>0){idx=0;break;} if(score>best){best=score;idx=i;}}
   string original="";
   if(n.Source=="Obsidian" && (n.Text??"").StartsWith("---")) {
    var fenced=Regex.Match(n.Text??"", @"\A---[ \t]*\r?\n(?<body>[\s\S]*?)\r?\n---[ \t]*(?:\r?\n|$)");
    if(fenced.Success) {
     string h=fenced.Groups["body"].Value;
     if(Regex.IsMatch(h,@"(?mi)^sensitive:[ \t]*['""]?(true|yes|1)['""]?[ \t]*$")) {n.Category="账户与安全";return;}
     var match=Regex.Match(h, @"(?m)^(category|categories|分类):[ \t]*([^\r\n]+)");
     if(match.Success)original=match.Groups[2].Value.Trim().Trim((char)34,(char)39);
    }
   }
   if(idx!=0){
    if(original=="联系地址" || original=="生活采购" || original=="家庭亲友" || original=="影视娱乐" || original=="健康医疗") {n.Category=original;return;}
    if(original=="日常杂记" && (idx==10 || best<3)){n.Category="个人与生活";return;}
    if(original=="工作业务" && (idx==10 || best<3)){n.Category="工作业务";return;}
   }
   n.Category=Categories[idx];
  }
  internal static string DisplayTitle(NoteData n) {
   if(n.Category=="账户与安全") return "私密笔记";
   string v=n.Title;
   if(string.IsNullOrWhiteSpace(v) || (n.Source=="Windows便笺" && v.StartsWith("Windows 便笺 ")))v=(n.Text??"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
   if(string.IsNullOrWhiteSpace(v))v="（空白笔记）";
   return v.Length>90?v.Substring(0,90)+"…":v;
  }
 }
}
