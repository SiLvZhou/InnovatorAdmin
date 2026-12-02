using Innovator.Client;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace InnovatorAdmin.Scripts
{
  [DisplayName("替换项")]
  public class ReplaceItem : IAsyncScript, ICancellableScript
  {
    [DisplayName("原始项 ID"), Description("待替换的原始项 ID")]
    public string OrigId { get; set; }
    [DisplayName("替换项 ID"), Description("用于替换原始项的项 ID")]
    public string ReplaceId { get; set; }
    [DisplayName("项类型"), Description("待替换项的类型")]
    public string Type { get; set; }
    [DisplayName("生成 SQL"), Description("仅生成替换所需的 SQL，不执行替换")]
    public bool GenerateSql { get; set; }

    public IPromise<string> Execute(IAsyncConnection conn)
    {
      var cancellation = new CancellationTokenSource();
      var run = ExecuteAsync(conn, cancellation.Token).ToPromise(cancellation);
      return run.Always(cancellation.Dispose);
    }

    Task<string> ICancellableScript.ExecuteAsync(IAsyncConnection connection, CancellationToken cancellation) =>
      ExecuteAsync(connection, cancellation);

    private async Task<string> ExecuteAsync(IAsyncConnection conn, CancellationToken cancellation)
    {
      var whereUsed = await GetWhereUsed(conn, this.Type, this.OrigId, cancellation).ConfigureAwait(false);
      var finalSql = new StringBuilder();
      string sql;
      string props;
      IReadOnlyResult res;
      foreach (var item in whereUsed)
      {
        cancellation.ThrowIfCancellationRequested();
        props = item.Properties.Select(p => p + " = '" + this.ReplaceId + "'").GroupConcat(", ");
        sql = "update innovator.[" + item.MainType.Replace(' ', '_') + "] set " + props + " where id ='" + item.MainId + "';";
        if (this.GenerateSql)
        {
          finalSql.AppendLine(sql);
        }
        else
        {
          res = await conn.ApplySql(sql, true).ToTask().ConfigureAwait(false);
          res.AssertNoError();
        }
      }

      cancellation.ThrowIfCancellationRequested();
      if (this.GenerateSql)
        return finalSql.ToString();
      return "处理完成。";
    }

    private async Task<IEnumerable<WhereUsedItem>> GetWhereUsed(IAsyncConnection conn, string type, string id, CancellationToken cancellation)
    {
      var lookup = conn.ApplyAsync(@"<AML>
                                                <Item type='SQL' action='SQL Process'>
                                                  <name>WhereUsed_General</name>
                                                  <PROCESS>CALL</PROCESS>
                                                  <ARG1>@0</ARG1>
                                                  <ARG2>@1</ARG2>
                                                </Item>
                                              </AML>", true, false, type, id);
      var result = lookup.ToTask().WaitAsync(cancellation);
      using var cancellationRegistration = cancellation.Register(lookup.Cancel);
      var whereUsed = await result.ConfigureAwait(false);
      return (
        from i in whereUsed.Items()
        where string.IsNullOrEmpty(type) || i.Property("parent_type").Value == type
        select new WhereUsedItem()
        {
          Type = i.Property("parent_type").Value,
          Id = i.Property("parent_id").Value,
          Icon = i.Property("icon").Value,
          MainType = i.Property("main_type").Value,
          MainId = i.Property("main_id").Value,
          Properties = i.Elements().OfType<IReadOnlyProperty>()
            .Where(p => p.Name.Length == 2 && p.Name[0] == 'p' && char.IsNumber(p.Name[1]))
            .Select(p => p.Value),
          Generation = i.Generation().AsInt(1),
          KeyedName = i.KeyedName().Value,
          MajorRev = i.MajorRev().Value
        }).ToList();
    }

    private class WhereUsedItem
    {
      public string Type { get; set; }
      public string Id { get; set; }
      public string Icon { get; set; }
      public string MainType { get; set; }
      public string MainId { get; set; }
      public IEnumerable<string> Properties { get; set; }
      public int Generation { get; set; }
      public string KeyedName { get; set; }
      public string MajorRev { get; set; }
    }
  }
}
