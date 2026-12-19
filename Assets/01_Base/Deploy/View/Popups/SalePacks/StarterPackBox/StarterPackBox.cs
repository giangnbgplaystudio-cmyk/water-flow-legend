using TigerForge;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

public class StarterPackBox : BasePackBox
{
    private static StarterPackBox instance;
    public static StarterPackBox Setup(bool isPostEventPopupClose = false)
    {
        if (instance == null)
        {
            instance = Instantiate(Resources.Load<StarterPackBox>(PathPrefabs.STARTER_PACK_BOX));
            instance.Init();
        }
        instance.InitState();
        instance.isPostEventPopupClose = isPostEventPopupClose;
        return instance;
    }


    [SerializeField] private Text SaleText;

    public override void InitState()
    {
        base.InitState();
        isPlayAnime = false;
        SaleText.text = string.Format(Localization.Get("s_sale_off"), (pack != null ? pack.salePercent : 0f).ToString("0.##"));
    }

    public Text EndTime;

    private bool isPlayAnime = false;

    private void Update()
    {
        
    }

    public override void Close()
    {
        if (!isPlayAnime)
        {
            base.Close();
            isPlayAnime = true;
        }
    }

    protected override void OnBuyPackSuccess()
    {
        Close();
    }
}
