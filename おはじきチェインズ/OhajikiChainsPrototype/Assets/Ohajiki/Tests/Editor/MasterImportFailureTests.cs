using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ohajiki.Tests
{
    public sealed class MasterImportFailureTests
    {
        static readonly XNamespace S="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        static readonly XNamespace R="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        string temporary;
        [TearDown] public void Cleanup()
        {
            if(temporary!=null && File.Exists(temporary))File.Delete(temporary);
        }
        static XDocument Read(ZipArchiveEntry entry)
        {
            using(var stream=entry.Open())return XDocument.Load(stream);
        }
        static Dictionary<string,string> FileHashes(string source)
        {
            // Include the published snapshot even on a first import, when it should remain absent.
            return Directory.GetFiles("Assets/Ohajiki","*.asset",SearchOption.AllDirectories)
                .Concat(new[]{source,MasterDataImporter.OutputPath}).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)
                .ToDictionary(path=>path,path=>File.Exists(path)?MasterDataImporter.Hash(path):null,StringComparer.OrdinalIgnoreCase);
        }
        static Dictionary<UnityEngine.Object,string> PrototypeState()
        {
            var home=AssetDatabase.LoadAssetAtPath<HubConfig>("Assets/Ohajiki/HubConfig.asset");
            var battle=AssetDatabase.LoadAssetAtPath<BattleTuning>("Assets/Ohajiki/BattleTuning.asset");
            Assert.NotNull(home);Assert.NotNull(battle);
            return new UnityEngine.Object[]{home,battle,home.shop,home.quests}.Concat(home.catalog)
                .Concat(battle.enemyDeck).Where(obj=>obj!=null).Distinct()
                .ToDictionary(obj=>obj,obj=>EditorJsonUtility.ToJson(obj));
        }
        void EditSheetCopy(string sheetName,Action<XDocument> edit)
        {
            using(var zip=ZipFile.Open(temporary,ZipArchiveMode.Update))
            {
                var workbook=Read(zip.GetEntry("xl/workbook.xml"));
                var sheet=workbook.Descendants(S+"sheet").Single(e=>(string)e.Attribute("name")==sheetName);
                var rel=Read(zip.GetEntry("xl/_rels/workbook.xml.rels")).Root.Elements()
                    .Single(e=>(string)e.Attribute("Id")== (string)sheet.Attribute(R+"id"));
                string target=(string)rel.Attribute("Target");
                target=target.StartsWith("/",StringComparison.Ordinal)?target.TrimStart('/'):"xl/"+target;
                var entry=zip.GetEntry(target);Assert.NotNull(entry);
                var document=Read(entry);
                edit(document);
                entry.Delete();
                using(var stream=zip.CreateEntry(target).Open())document.Save(stream);
            }
        }
        void ChangeCopyCell(string sheetName,string address,string replacement)
        {
            EditSheetCopy(sheetName,document=>{
                var cell=document.Descendants(S+"c").Single(c=>(string)c.Attribute("r")==address);
                if(replacement==null)cell.Remove();
                else
                {
                    cell.RemoveNodes();cell.SetAttributeValue("t","inlineStr");
                    cell.Add(new XElement(S+"is",new XElement(S+"t",replacement)));
                }
            });
        }
        void ReplaceDataRows(string sheet,params string[][] values)
        {
            EditSheetCopy(sheet,document=>{
                var data=document.Descendants(S+"sheetData").Single();
                data.Elements(S+"row").Where(r=>(int)r.Attribute("r")>=4).Remove();
                for(int i=0;i<values.Length;i++)
                {
                    int number=i+4;
                    var row=new XElement(S+"row",new XAttribute("r",number));
                    for(int j=0;j<values[i].Length;j++)
                    {
                        if(values[i][j]==null)continue;
                        string address=((char)('B'+j)).ToString()+number;
                        row.Add(new XElement(S+"c",new XAttribute("r",address),new XAttribute("t","inlineStr"),
                            new XElement(S+"is",new XElement(S+"t",values[i][j]))));
                    }
                    data.Add(row);
                }
            });
        }
        [TestCase("day-2","2",null)]
        [TestCase("day-2","3","連番")]
        [TestCase("day-1","2","重複")]
        public void LoginBonusImportsItemsAndSpiritsAndValidatesRewardRows(string secondId,string secondDay,string error)
        {
            string source=MasterDataImporter.DefaultPath;
            temporary=Path.Combine(Path.GetDirectoryName(source),"ohajiki-login-test-"+Guid.NewGuid().ToString("N")+".xlsx");
            File.Copy(source,temporary);
            ReplaceDataRows("ログインボーナス",new[]{"LB-TEST","2","プレミアム応援","1","2026-01-01","2027-01-01"});
            ReplaceDataRows("ログインボーナス報酬",
                new[]{"day-1","LB-TEST","1","0",null,"ITEM0000_0000","50"},
                new[]{secondId,"LB-TEST",secondDay,"1","SP0000_0000",null,"2"});
            if(error!=null)
            {
                StringAssert.Contains(error,Assert.Throws<InvalidDataException>(()=>{
                    using(var stage=MasterDataImporter.Prepare(temporary)){}
                }).Message);
                return;
            }
            using(var stage=MasterDataImporter.Prepare(temporary))
            {
                var bonus=stage.Data.home.loginBonuses.Single();
                Assert.AreEqual("LB-TEST",bonus.id);Assert.AreEqual(2,bonus.type);Assert.IsTrue(bonus.repeat);
                CollectionAssert.AreEqual(new[]{1,2},bonus.rewards.Select(r=>r.day));
                CollectionAssert.AreEqual(new[]{50,2},bonus.rewards.Select(r=>r.amount));
                Assert.AreEqual(-1,bonus.rewards[0].spiritIndex);Assert.AreEqual(ShopRewardKind.Medals,bonus.rewards[0].kind);
                Assert.AreEqual("SP0000_0000",stage.Data.home.catalog[bonus.rewards[1].spiritIndex].masterId);
            }
        }
        [TestCase("NPCデッキ","sp_id","MISSING_SPIRIT_REFERENCE","参照先")]
        [TestCase("スピリター","hp",null,"必須値")]
        [TestCase("スピリター","sp_tex_id","MissingPortraitForImportTest","テクスチャが見つかりません")]
        public void InvalidInputRejectsTheStageWithoutChangingAnySourceOrPublishedData(string sheet,string field,string replacement,string reason)
        {
            string source=MasterDataImporter.DefaultPath;
            var filesBefore=FileHashes(source);var objectsBefore=PrototypeState();
            var row=MasterWorkbook.Read(source).Index(sheet).Values.OrderBy(r=>r.Number).First();
            string column=row.Columns[field],address=column+row.Number;
            // Keep references to the same sibling Texture directory when testing a damaged copy.
            temporary=Path.Combine(Path.GetDirectoryName(source),"ohajiki-master-reject-"+Guid.NewGuid().ToString("N")+".xlsx");
            File.Copy(source,temporary);
            ChangeCopyCell(sheet,address,replacement);
            string temporaryHash=MasterDataImporter.Hash(temporary);
            var error=Assert.Throws<InvalidDataException>(()=>{
                using(var stage=MasterDataImporter.Prepare(temporary)){}
            });
            StringAssert.Contains(sheet+"!"+address,error.Message);StringAssert.Contains(reason,error.Message);
            Assert.AreEqual(temporaryHash,MasterDataImporter.Hash(temporary),"Even rejected input is read-only");
            var filesAfter=FileHashes(source);
            CollectionAssert.AreEquivalent(filesBefore.Keys,filesAfter.Keys,"No asset file may be added or removed");
            foreach(var file in filesBefore)Assert.AreEqual(file.Value,filesAfter[file.Key],file.Key);
            foreach(var state in objectsBefore)Assert.AreEqual(state.Value,EditorJsonUtility.ToJson(state.Key),state.Key.name);
        }
    }
}
