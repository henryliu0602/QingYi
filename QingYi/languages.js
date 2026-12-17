globalThis.QYLanguages = Object.freeze({
  "af": "南非荷兰语",
  "ar": "阿拉伯语",
  "az": "阿塞拜疆语",
  "be": "白俄罗斯语",
  "bg": "保加利亚语",
  "bn": "孟加拉语",
  "bs": "波斯尼亚语",
  "ca": "加泰罗尼亚语",
  "cs": "捷克语",
  "da": "丹麦语",
  "de": "德语",
  "el": "希腊语",
  "en": "英语",
  "es": "西班牙语",
  "et": "爱沙尼亚语",
  "eu": "巴斯克语",
  "fa": "波斯语",
  "fi": "芬兰语",
  "fr": "法语",
  "gl": "加利西亚语",
  "gu": "古吉拉特语",
  "he": "希伯来语",
  "hi": "印地语",
  "hr": "克罗地亚语",
  "hu": "匈牙利语",
  "id": "印度尼西亚语",
  "is": "冰岛语",
  "it": "意大利语",
  "ja": "日语",
  "kn": "卡纳达语",
  "ko": "韩语",
  "lt": "立陶宛语",
  "lv": "拉脱维亚语",
  "ml": "马拉雅拉姆语",
  "mr": "马拉地语",
  "ms": "马来语",
  "nb": "挪威语（书面语）",
  "nl": "荷兰语",
  "pl": "波兰语",
  "pt": "葡萄牙语",
  "ro": "罗马尼亚语",
  "ru": "俄语",
  "sk": "斯洛伐克语",
  "sl": "斯洛文尼亚语",
  "sq": "阿尔巴尼亚语",
  "sr": "塞尔维亚语",
  "sv": "瑞典语",
  "ta": "泰米尔语",
  "te": "泰卢固语",
  "th": "泰语",
  "tl": "菲律宾语",
  "tr": "土耳其语",
  "ug": "维吾尔语",
  "uk": "乌克兰语",
  "ur": "乌尔都语",
  "vi": "越南语"
});
globalThis.QYBundled = Object.freeze(["en","ja","ko","fr","de","es","ru","it","pt","ar","vi"]);

// A Chinese sentence remains Chinese when it contains brands, figures or abbreviations.
// Test the selection itself so an English word in a Chinese page can still be looked up.
globalThis.QYChinese = function(text) {
  if (!text || !/\p{Script=Han}/u.test(text) ||
      /[\p{Script=Hiragana}\p{Script=Katakana}\p{Script=Hangul}]/u.test(text)) return false;
  const han=(text.match(/\p{Script=Han}/gu)||[]).length;
  const other=(text.match(/[^\p{Script=Han}\P{L}]/gu)||[]).length;
  return !other || han*2>=other || (han>=2 && (text.match(/[a-zA-Z]{2,}/g)||[]).length<=2);
};
